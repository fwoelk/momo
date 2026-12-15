import assert from "node:assert/strict";
import http from "node:http";
import type { RegisteredHttpRoute } from "../src/register.js";

// Serves the plugin's routes for the tests, through the same match-and-handle loop the gateway uses.
export async function startServer(routes: RegisteredHttpRoute[]) {
  const server = http.createServer(async (req, res) => {
    const pathname = (req.url ?? "/").split("?")[0];
    for (const route of routes) {
      const matched = route.match === "prefix" ? pathname.startsWith(route.path) : pathname === route.path;
      if (matched && (await route.handler(req, res))) {
        return;
      }
    }
    res.statusCode = 404;
    res.end("Not Found");
  });
  await new Promise<void>((resolve) => server.listen(0, "127.0.0.1", resolve));
  const address = server.address();
  assert.ok(address && typeof address === "object");
  return {
    baseUrl: `http://127.0.0.1:${address.port}`,
    port: address.port,
    close: () => new Promise<void>((resolve, reject) => server.close((err) => (err ? reject(err) : resolve()))),
  };
}
