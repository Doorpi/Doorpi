import http from 'node:http';
import { ArtworkCatalog } from './worker.mjs';

const cache = new Map();
const catalog = new ArtworkCatalog({storage: {get: k => cache.get(k), put: (k,v) => cache.set(k,v), delete:k => cache.delete(k)}}, process.env);
http.createServer(async (req,res) => {
    try {
        const url = new URL(req.url, 'http://localhost:8787');
        const result = req.method === 'GET' && url.pathname === '/v1/games'
            ? await catalog.fetch(new Request(url)) : new Response(null,{status:404});
        res.writeHead(result.status,Object.fromEntries(result.headers));
        res.end(await result.text());
    } catch { res.writeHead(500); res.end(); }
}).listen(8787,'127.0.0.1');
