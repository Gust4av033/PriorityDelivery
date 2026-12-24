let csrf = '';
export class ApiError extends Error {
  constructor(
    message: string,
    public status: number,
  ) {
    super(message);
  }
}
export async function refreshCsrf() {
  const r = await fetch('/api/auth/csrf', { credentials: 'same-origin' });
  if (!r.ok) throw new ApiError('No se pudo obtener la sesión de seguridad.', r.status);
  csrf = (await r.json()).token;
}
export async function api<T>(
  path: string,
  body?: unknown,
  method = body === undefined ? 'GET' : 'POST',
  key?: string,
): Promise<T> {
  if (body !== undefined && !csrf) await refreshCsrf();
  const r = await fetch(`/api${path}`, {
    method,
    credentials: 'same-origin',
    headers:
      body === undefined
        ? {}
        : {
            'Content-Type': 'application/json',
            'X-CSRF-TOKEN': csrf,
            'Idempotency-Key': key ?? crypto.randomUUID(),
          },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  if (!r.ok) {
    const problem = await r.json().catch(() => ({}));
    if (r.status === 401) window.dispatchEvent(new Event('session-expired'));
    throw new ApiError(
      problem.title ??
        (r.status === 401
          ? 'Credenciales incorrectas o sesión vencida.'
          : r.status === 403
            ? 'Tu rol no permite esta operación.'
            : r.status === 429
              ? 'Demasiados intentos. Espera un minuto.'
              : 'No se pudo conectar con el servicio.'),
      r.status,
    );
  }
  return r.status === 204 ? (undefined as T) : await r.json();
}
export const money = (n: number | null | undefined) =>
  n == null ? '—' : new Intl.NumberFormat('es-SV', { style: 'currency', currency: 'USD' }).format(n);
export const date = (s: string | null | undefined) =>
  s
    ? new Intl.DateTimeFormat('es-SV', {
        dateStyle: 'medium',
        timeStyle: 'short',
        timeZone: 'America/El_Salvador',
      }).format(new Date(s))
    : '—';
export function localInput(s = new Date().toISOString()) {
  return new Date(new Date(s).getTime() - 6 * 3600000).toISOString().slice(0, 16);
}
export function utc(s: string) {
  if (!s) throw new Error('Indica la fecha y hora.');
  return new Date(`${s}:00-06:00`).toISOString();
}
