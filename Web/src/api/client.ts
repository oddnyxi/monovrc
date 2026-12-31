export class ApiError extends Error {
  constructor(message: string, readonly status: number) {
    super(message);
  }
}

type Method = 'GET' | 'POST' | 'PUT' | 'DELETE';

export interface Options {
  body?: unknown;
  raw?: Blob;
  headers?: Record<string, string>;
}

export async function api<T = unknown>(method: Method, path: string, options: Options = {}): Promise<T> {
  let response: Response;
  try {
    response = await fetch(`/api/1${path}`, {
      method,
      credentials: 'same-origin',
      headers: {
        'x-nebula-site': '1',
        ...(options.body !== undefined && { 'content-type': 'application/json' }),
        ...options.headers,
      },
      body: options.raw ?? (options.body === undefined ? undefined : JSON.stringify(options.body)),
    });
  } catch {
    throw new ApiError("The server isn't answering. Check your connection and try again.", 0);
  }
  const data: unknown = await response.json().catch(() => null);
  if (!response.ok) {
    const { error } = (data ?? {}) as { error?: { message?: string } };
    throw new ApiError(error?.message ?? `The server answered with error ${response.status}.`, response.status);
  }
  return data as T;
}

export const get = <T>(path: string) => api<T>('GET', path);

export async function getAll<T>(path: string): Promise<T[]> {
  const size = 100;
  const out: T[] = [];
  for (let offset = 0; offset < 3000; offset += size) {
    const page = await get<T[]>(`${path}${path.includes('?') ? '&' : '?'}n=${size}&offset=${offset}`);
    out.push(...page);
    if (page.length < size) break;
  }
  return out;
}

export function basicAuth(name: string, password: string) {
  return { authorization: `Basic ${btoa(`${encodeURIComponent(name)}:${encodeURIComponent(password)}`)}` };
}
