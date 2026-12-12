using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Doorpi;
using Doorpi.Emulators;

int checks = 0;
void Check(bool value, string test)
{
    if (!value) throw new Exception(test);
    checks++;
}

var root = Path.Combine(AppContext.BaseDirectory, "fixtures", Guid.NewGuid().ToString("N"));
var icons = Directory.CreateDirectory(Path.Combine(root, "eden", "icons")).FullName;
const string title = "0100000000010000";
var rom = new GameModel { EmulatorId = "fixture", RomPath = Path.Combine(root, "test.nsp"),
    IconBase64 = "windows-file", LogoImage = "manual.png", IgdbId = 42 };
bool Scan(string system = "eden", string id = title) => EmulatorGameIcon.Refresh(rom, system,
    Path.Combine(root, "emulator.exe"), id, root, (_, _) => null);
Check(rom.DisplayIcon == "", "Ignore old Windows document icon before the first scan");
Check(new GameModel { IconBase64 = "pc" }.DisplayIcon == "pc", "Keep native game icons");
Check(Scan() && rom.IconBase64 == "" && !Scan(), "Empty cache clears legacy entry once");

var png = new PngBitmapEncoder();
png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(256, 256, 96, 96, PixelFormats.Bgra32, null,
    Enumerable.Repeat((byte)123,256 * 256 * 4).ToArray(),256 * 4)));
using var buffer = new MemoryStream();
png.Save(buffer);
byte[] image = buffer.ToArray();
string iconFile = Path.Combine(icons, $"eden-{title}.ico");
using (var ico = new BinaryWriter(File.Create(iconFile)))
{
    ico.Write(new byte[] { 0,0,1,0,1,0,0,0,0,0,1,0,32,0 });
    ico.Write(image.Length);
    ico.Write(22);
    ico.Write(image);
}
Check(!Scan("eden", "0100000000010001") && !Scan("eden", "../other"), "Exact title ID required");
Check(Scan() && rom.DisplayIcon.Length > 0, "Eden shortcut icon");
using var decoded = new MemoryStream(Convert.FromBase64String(rom.DisplayIcon));
var frame = new PngBitmapDecoder(decoded, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
Check(frame.PixelWidth == 96 && frame.PixelHeight == 96, "Bounded PNG preserving aspect ratio");
rom = JsonSerializer.Deserialize<GameModel>(JsonSerializer.Serialize(rom))!;
Check(!Scan() && rom.DisplayIcon.Length != 0, "Reuse a saved icon");
File.WriteAllBytes(iconFile, [0, 1, 2]);
Check(Scan() && rom.DisplayIcon == "", "Broken icon does not become a Windows fallback");
Check(rom.LogoImage == "manual.png" && rom.IgdbId == 42, "Artwork and catalog identity preserved");

var game = Directory.CreateDirectory(Path.Combine(root, "PS3_GAME")).FullName;
rom.RomPath = Path.Combine(game, "USRDIR", "EBOOT.BIN");
File.WriteAllBytes(Path.Combine(game, "PARAM.SFO"), []);
File.WriteAllBytes(Path.Combine(game, "ICON0.PNG"), image);
Check(Scan("rpcs3") && rom.DisplayIcon.Length > 0, "PS3 directory icon");
var metadata = Directory.CreateDirectory(Path.Combine(root, "CUSA00001", "sce_sys")).FullName;
rom.RomPath = Path.Combine(root, "CUSA00001", "eboot.bin");
File.WriteAllBytes(Path.Combine(metadata, "param.sfo"), []);
File.WriteAllBytes(Path.Combine(metadata, "icon0.png"), image);
Check(Scan("shadps4") && rom.DisplayIcon.Length > 0, "PS4 directory icon");
rom.RomPath = Path.Combine(root, "EBOOT.PBP");
using (var pbp = new BinaryWriter(File.Create(rom.RomPath)))
{
    pbp.Write("\0PBP"u8);
    pbp.Write(0);
    pbp.Write(40);
    pbp.Write(40);
    for (int i = 0; i < 6; i++) pbp.Write(40 + image.Length);
    pbp.Write(image);
}
Check(Scan("ppsspp") && rom.DisplayIcon.Length > 0, "PSP PBP icon");
rom.RomPath = Path.Combine(root, "test.iso");
File.WriteAllBytes(rom.RomPath, [1]);
Check(EmulatorGameIcon.Refresh(rom, "ppsspp", "", "", root,
    (_, parts) => parts.SequenceEqual(["PSP_GAME", "ICON0.PNG"]) ? image : null) && rom.DisplayIcon.Length > 0,
    "PSP ISO icon via simulated ISO reader");
rom.RomPath = Path.Combine(root, "test.vpk");
using (var archive = ZipFile.Open(rom.RomPath, ZipArchiveMode.Create))
using (var entry = archive.CreateEntry("sce_sys/icon0.png").Open()) entry.Write(image);
Check(Scan("vita3k") && rom.DisplayIcon.Length > 0, "Vita archive icon");
Check(Scan("custom") && rom.DisplayIcon == "", "Unsupported systems omit the icon");
Console.WriteLine($"PASS: {checks} emulator icon checks using local fixtures.");
