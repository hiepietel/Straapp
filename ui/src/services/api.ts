import { getAccessToken, sessionEnded } from "./auth";

/** What the API sends alongside an error status (RFC 9457 problem details). */
interface ProblemDetails {
  title?: string;
  detail?: string;
}

/** The API answered with an error status; the message is its own explanation. */
export class ApiError extends Error {
  override name = "ApiError";
  readonly status: number;

  constructor(message: string, status: number) {
    super(message);
    this.status = status;
  }
}

/** An array is sent as the same key repeated (`?year=2025&year=2024`), which ASP.NET reads as a list. */
export type QueryParams = Record<string, string | number | readonly (string | number)[] | undefined>;

/** GET from the Straapp API (Vite proxies /api in dev), with the login token. */
export function apiGet<T>(path: string, params: QueryParams = {}, signal?: AbortSignal): Promise<T> {
  const query = new URLSearchParams(
    Object.entries(params).flatMap(([key, value]) =>
      value === undefined ? [] : (Array.isArray(value) ? value : [value]).map((v) => [key, String(v)])
    )
  ).toString();

  return request<T>("GET", `${path}${query ? `?${query}` : ""}`, signal);
}

/** POST to the Straapp API, without a body, with the login token. */
export function apiPost<T>(path: string): Promise<T> {
  return request<T>("POST", path);
}

async function request<T>(method: "GET" | "POST", url: string, signal?: AbortSignal): Promise<T> {
  const token = getAccessToken();
  const res = await fetch(url, {
    method,
    headers: { Accept: "application/json", ...(token && { Authorization: `Bearer ${token}` }) },
    ...(signal && { signal }),
  });

  if (res.status === 401) {
    sessionEnded();
    throw new ApiError("Your session has ended. Please log in again.", res.status);
  }
  if (!res.ok) {
    const problem = (await res.json().catch((): ProblemDetails => ({}))) as ProblemDetails;
    throw new ApiError(problem.detail ?? problem.title ?? `The Straapp API responded with ${res.status}.`, res.status);
  }

  return readJson<T>(res);
}

/**
 * The body as JSON. An HTML page instead means the request never reached the API:
 * Vite answers unknown paths with index.html when its /api proxy isn't set up.
 */
export async function readJson<T>(res: Response): Promise<T> {
  if (!res.headers.get("Content-Type")?.includes("json")) {
    throw new Error("Got a web page instead of the Straapp API's answer. Restart `npm run dev` so the /api proxy is active.");
  }
  return (await res.json()) as T;
}
