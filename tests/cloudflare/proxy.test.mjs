import test from "node:test";
import assert from "node:assert/strict";
import { proxy } from "../../functions/_shared/proxy.js";

const env = { BACKEND_ORIGIN: "https://backend.example" };

test("forwards a same-origin API request and preserves authentication cookies", async (t) => {
  let forwarded;
  t.mock.method(globalThis, "fetch", async (request) => {
    forwarded = request;
    return new Response("ok", {
      headers: {
        "Set-Cookie": "trasy.auth=value; HttpOnly; Secure; SameSite=Lax",
        "Access-Control-Allow-Origin": "https://unrelated.example",
      },
    });
  });
  const request = new Request("https://pages.example/api/auth/login?useCookies=true", {
    method: "POST",
    headers: {
      Origin: "https://pages.example", Cookie: "trasy.auth=old",
      "X-Forwarded-Host": "evil.example", Forwarded: "host=evil.example",
    },
    body: "{}",
  });

  const response = await proxy({ request, env });
  assert.equal(forwarded.url, "https://backend.example/api/auth/login?useCookies=true");
  assert.equal(forwarded.headers.get("cookie"), "trasy.auth=old");
  assert.equal(forwarded.headers.get("x-forwarded-host"), null);
  assert.equal(forwarded.headers.get("forwarded"), null);
  assert.equal(forwarded.redirect, "manual");
  assert.equal(await forwarded.text(), "{}");
  assert.match(response.headers.get("set-cookie"), /trasy\.auth=value/);
  assert.equal(response.headers.get("cache-control"), "no-store");
  assert.equal(response.headers.get("access-control-allow-origin"), null);
});

test("rejects cross-origin requests and invalid configured backends", async (t) => {
  const fetch = t.mock.method(globalThis, "fetch", async () => { throw new Error("must not call fetch"); });
  const crossOrigin = new Request("https://pages.example/api/routes", {
    headers: { Origin: "https://evil.example" },
  });
  assert.equal((await proxy({ request: crossOrigin, env })).status, 403);

  const request = new Request("https://pages.example/api/routes");
  for (const value of [undefined, "http://backend.example", "https://u:p@backend.example",
    "https://backend.example/path", "https://backend.example?x=1", "https://pages.example"]) {
    assert.equal((await proxy({ request, env: { BACKEND_ORIGIN: value } })).status, 503);
  }
  assert.equal(fetch.mock.callCount(), 0);
});

test("blocks redirects and reports an unavailable backend", async (t) => {
  t.mock.method(globalThis, "fetch", async () => new Response(null, {
    status: 302, headers: { Location: "https://evil.example/" },
  }));
  const request = new Request("https://pages.example/health");
  const response = await proxy({ request, env });
  assert.equal(response.status, 502);
  assert.equal(response.headers.get("location"), null);
});
