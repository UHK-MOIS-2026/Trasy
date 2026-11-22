import { proxy } from "./proxy.mjs";

export default {
  fetch(request, env) {
    const path = new URL(request.url).pathname.toLowerCase();
    if (path === "/api" || path.startsWith("/api/") || path === "/health") {
      return proxy({ request, env });
    }
    if (path === "/mcp" || path.startsWith("/mcp/") ||
        path === "/swagger" || path.startsWith("/swagger/")) {
      return new Response("Not found", { status: 404 });
    }
    return env.ASSETS.fetch(request);
  },
};
