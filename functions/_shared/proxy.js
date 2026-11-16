// The browser stays on the Pages origin; only the operator chooses the backend.
export async function proxy(context) {
  const incoming = new URL(context.request.url);
  const origin = context.request.headers.get("Origin");
  if (origin && origin !== incoming.origin) return new Response("Forbidden", { status: 403 });

  let backend;
  try {
    backend = new URL(context.env.BACKEND_ORIGIN);
    if (backend.protocol !== "https:" || backend.username || backend.password ||
        backend.pathname !== "/" || backend.search || backend.hash || backend.host === incoming.host)
      throw new Error("Invalid backend origin");
  } catch {
    return new Response("Backend is not configured", { status: 503 });
  }

  backend.pathname = incoming.pathname;
  backend.search = incoming.search;
  const headers = new Headers(context.request.headers);
  headers.delete("host");
  headers.delete("forwarded");
  for (const name of [...headers.keys()]) {
    if (name.toLowerCase().startsWith("x-forwarded-")) headers.delete(name);
  }
  try {
    const upstream = await fetch(new Request(backend, {
      method: context.request.method,
      headers,
      body: ["GET", "HEAD"].includes(context.request.method) ? undefined : context.request.body,
      redirect: "manual",
      duplex: "half",
    }));
    // Never redirect browsers to the backend or forward cookies across redirects.
    if (upstream.status >= 300 && upstream.status < 400)
      return new Response("Unexpected backend redirect", { status: 502 });
    const response = new Response(upstream.body, upstream);
    response.headers.set("Cache-Control", "no-store");
    for (const name of [...response.headers.keys()]) {
      if (name.toLowerCase().startsWith("access-control-")) response.headers.delete(name);
    }
    return response;
  } catch {
    return new Response("Backend unavailable", { status: 502 });
  }
}
