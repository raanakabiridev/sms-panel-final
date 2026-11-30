import { reactive } from "vue";

const root = import.meta.env.VITE_API_BASE_URL || "/api";
export const session = reactive({ user: null, accessToken: "" });
let pendingRefresh;

async function call(path, { body, method = "GET", headers = {} } = {}) {
  const requestHeaders = { ...headers };
  if (session.accessToken)
    requestHeaders.Authorization = `Bearer ${session.accessToken}`;
  const multipart = body instanceof FormData;
  if (body && !multipart) requestHeaders["Content-Type"] = "application/json";
  return fetch(root + path, {
    method,
    headers: requestHeaders,
    credentials: "include",
    body: body ? (multipart ? body : JSON.stringify(body)) : undefined,
  });
}

async function decode(response) {
  const data = response.headers.get("content-type")?.includes("json")
    ? await response.json()
    : undefined;
  if (!response.ok)
    throw new Error(
      data?.type?.startsWith("urn:sms-panel:")
        ? data.title
        : {
            401: "نشست شما منقضی شده است.",
            403: "به این عملیات دسترسی ندارید.",
            429: "لطفاً کمی بعد دوباره تلاش کنید.",
          }[response.status] || "در پردازش درخواست خطایی رخ داد.",
    );
  return data;
}

export function refresh() {
  pendingRefresh ??= call("/auth/refresh", { method: "POST" })
    .then(decode)
    .then((data) => Object.assign(session, data))
    .catch(() => Object.assign(session, { user: null, accessToken: "" }))
    .finally(() => {
      pendingRefresh = null;
    });
  return pendingRefresh;
}

export async function api(path, options) {
  let response = await call(path, options);
  if (response.status === 401 && !path.startsWith("/auth/")) {
    await refresh();
    if (session.user) response = await call(path, options);
  }
  return decode(response);
}

export const list = (module, params = {}) =>
  api(
    "/modules/" +
      module +
      "?" +
      new URLSearchParams(
        Object.entries(params).filter(
          ([, value]) => value !== null && value !== undefined && value !== "",
        ),
      ),
  );
export async function logout() {
  await api("/auth/logout", { method: "POST" });
  Object.assign(session, { user: null, accessToken: "" });
}
