using System.IO;
using System.Text.Json;

namespace Doorpi.Steam;

// Compare each installation's progress with its own baseline for this play session.
// A first observation cannot establish ownership of an older unlock.
internal sealed class LocalTrophySession(DateTimeOffset started)
{
    private readonly Dictionary<string,Dictionary<string,long>> previous = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string,long> pending=new(StringComparer.Ordinal);
    internal void SetBaseline(string path, Dictionary<string,long> earned) => previous[path] = earned;
    public void Acknowledge(IEnumerable<string> ids) { foreach(var id in ids)pending.Remove(id); }
    internal bool HasSessionTimestamp(long stamp) =>
        stamp > 0 && stamp >= started.ToUnixTimeSeconds() && stamp <= DateTimeOffset.UtcNow.AddSeconds(2).ToUnixTimeSeconds();

    public Dictionary<string,long> Observe(string source, Dictionary<string,long> earned)
    {
        previous.TryGetValue(source,out var baseline);

        foreach(var (id,stamp) in earned)
        {
            if(baseline!=null && baseline.TryGetValue(id,out var old) && old==stamp) continue;
            bool duringSession=HasSessionTimestamp(stamp);
            if(duringSession || (stamp==0 && baseline!=null && !baseline.ContainsKey(id))) pending[id]=stamp;
        }
        previous[source]=earned;
        return new(pending,StringComparer.Ordinal);
    }

    private string[]? sessionSources;
    internal string[] ProgressSources(int app,string executable)
    {
        return sessionSources ??= Sources(app,executable)
            .Concat(LocalSteamCatalog.DllDirectories(executable).SelectMany(dir=>new[]{
                Path.Combine(dir,"SteamData","user_stats.ini"),Path.Combine(dir,"user_stats.ini")}))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static IEnumerable<string> Sources(int app,string? executable=null)
    {
        if(executable!=null)
        {
            foreach(var directory in LocalSteamCatalog.RuntimeDirectories(executable))
            {
                yield return Path.Combine(directory,"SteamData","user_stats.ini");
                yield return Path.Combine(directory,"user_stats.ini");
            }
        }
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments),"Steam","TENOKE",app.ToString(),"SteamData","user_stats.ini");
        string stats = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments),"OnlineFix",app.ToString(),"Stats");
        yield return Path.Combine(stats,"achievements.ini");
        yield return Path.Combine(stats,"achievements.json");
        foreach(var folder in new[]{"GSE Saves","Goldberg SteamEmu Saves"})
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),folder,app.ToString(),"achievements.json");
        foreach(var folder in new[]{"CODEX","RUNE"})
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments),"Steam",folder,app.ToString(),"achievements.ini");
    }

    public static Dictionary<string,long> Read(string path)
    {
        var earned=new Dictionary<string,long>(StringComparer.Ordinal);
        if(!File.Exists(path)) return earned;
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        if(stream.Length>8*1024*1024) throw new InvalidDataException("Registro de conquistas muito grande.");
        if(Path.GetExtension(path).Equals(".ini",StringComparison.OrdinalIgnoreCase))
        {
            using var reader=new StreamReader(stream);
            string section="";
            bool sectionEarned=false;
            long sectionTime=0;
            while(reader.ReadLine() is string raw)
            {
                string line=raw.Trim();
                if(line.StartsWith('[') && line.EndsWith(']'))
                {
                    if(sectionEarned) earned[section]=sectionTime;
                    section=line[1..^1].Trim();
                    sectionEarned=false;
                    sectionTime=0;
                    continue;
                }
                int split=line.IndexOf('=');
                if(split<1 || section.Length==0)continue;
                string field=line[..split].Trim(),value=line[(split+1)..].Trim();
                if(section.Equals("Achievements",StringComparison.OrdinalIgnoreCase))
                {
                    if(Path.GetFileName(path).Equals("user_stats.ini",StringComparison.OrdinalIgnoreCase))
                    {
                        if(!value.StartsWith('{') || !value.EndsWith('}')) continue;
                        bool unlocked=false;
                        long stamp=0;
                        foreach(var part in value[1..^1].Split(','))
                        {
                            var pair=part.Split('=',2,StringSplitOptions.TrimEntries);
                            if(pair.Length!=2)continue;
                            if(pair[0].Equals("unlocked",StringComparison.OrdinalIgnoreCase)) unlocked=pair[1].ToLowerInvariant() is "true" or "1" or "yes";
                            else if(pair[0].Equals("time",StringComparison.OrdinalIgnoreCase)) long.TryParse(pair[1],out stamp);
                        }
                        if(unlocked) earned[field.Trim('"')]=stamp;
                    }
                    else if(value=="1") earned[field]=0;
                }
                else if(field.Equals("Achieved",StringComparison.OrdinalIgnoreCase))
                    sectionEarned=value=="1" || value.Equals("true",StringComparison.OrdinalIgnoreCase);
                else if(field.ToLowerInvariant() is "timestamp" or "unlocktime" or "timeunlocked")
                {
                    if(long.TryParse(value,out long seconds) && seconds>0)
                        sectionTime=field.Equals("TimeUnlocked",StringComparison.OrdinalIgnoreCase) && value.Length==7 ? seconds*1000 : seconds;
                }
            }
            if(sectionEarned) earned[section]=sectionTime;
            return earned;
        }
        using var json=JsonDocument.Parse(stream);
        void ReadJsonRow(string name, JsonElement row)
        {
            if(name.Length>0 && row.ValueKind==JsonValueKind.Object && row.TryGetProperty("earned",out var flag) && flag.ValueKind==JsonValueKind.True)
                earned[name]=row.TryGetProperty("earned_time",out var time) && time.ValueKind==JsonValueKind.Number && time.TryGetInt64(out long stamp) ? stamp : 0;
        }
        if(json.RootElement.ValueKind==JsonValueKind.Array)
        {
            foreach(var row in json.RootElement.EnumerateArray())
                if(row.ValueKind==JsonValueKind.Object && row.TryGetProperty("name",out var name) && name.ValueKind==JsonValueKind.String)
                    ReadJsonRow(name.GetString()!,row);
        }
        else foreach(var row in json.RootElement.EnumerateObject()) ReadJsonRow(row.Name,row.Value);
        return earned;
    }
}
