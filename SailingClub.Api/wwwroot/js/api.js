import { store } from './store.js';
const cookie = n => document.cookie.match(new RegExp(`(?:^|; )${n}=([^;]+)`))?.[1] ?? '';

// Antiforgery token is bound to the current identity: call on boot and after login/logout.
export const ensureCsrf = () => fetch('/api/auth/csrf', { credentials: 'same-origin' });

export async function api(path, { method = 'GET', body } = {}) {
  const res = await fetch(`/api${path}`, {
    method,
    credentials: 'same-origin',
    headers: {
      'Content-Type': 'application/json', 'X-XSRF-TOKEN': decodeURIComponent(cookie('XSRF-TOKEN')),
      // An Admin or Secretary acting for a member: portal calls are about that member. The server ignores this for other roles.
      ...(store.actAs && (path === '/me' || path.startsWith('/me/')) ? { 'X-Act-As-Member': String(store.actAs) } : {})
    },
    body: body === undefined ? undefined : JSON.stringify(body)
  });
  if (res.status === 401 && path !== '/auth/login' && path !== '/auth/me') {
    store.user = null;
    location.hash = '#/login';
    throw { title: 'Please sign in again.' };
  }
  if (!res.ok) throw await res.json().catch(() => ({ title: res.statusText, status: res.status }));
  return res.status === 204 ? null : res.json();
}

// Turns a ProblemDetails / validation problem into one readable sentence.
export function describeError(e) {
  if (e?.errors) return Object.values(e.errors).flat().join(' ');
  return e?.detail || e?.title || 'Something went wrong. Try again.';
}
