import { store } from './store.js';
const cookie = n => document.cookie.match(new RegExp(`(?:^|; )${n}=([^;]+)`))?.[1] ?? '';

// Antiforgery token is bound to the current identity: call on boot and after login/logout.
export const ensureCsrf = () => fetch('/api/auth/csrf', { credentials: 'same-origin' });

export function api(path, { method = 'GET', body } = {}) {
  return send(path, {
    method,
    headers: {
      'Content-Type': 'application/json',
      // An Admin or Secretary acting for a member: portal calls are about that member. The server ignores this for other roles.
      ...(store.actAs && (path === '/me' || path.startsWith('/me/')) ? { 'X-Act-As-Member': String(store.actAs) } : {})
    },
    body: body === undefined ? undefined : JSON.stringify(body)
  });
}

// Posts a file (multipart form). The browser sets the Content-Type with its boundary, so it is not set here.
export function upload(path, formData) {
  return send(path, { method: 'POST', body: formData });
}

async function send(path, { method, headers = {}, body }) {
  const res = await fetch(`/api${path}`, {
    method,
    credentials: 'same-origin',
    headers: { ...headers, 'X-XSRF-TOKEN': decodeURIComponent(cookie('XSRF-TOKEN')) },
    body
  });
  if (res.status === 401 && path !== '/auth/login' && path !== '/auth/me') {
    store.user = null;
    location.hash = '#/login';
    throw { title: 'Please sign in again.' };
  }
  if (res.status === 413) throw { title: 'The file is too big to upload.' };
  if (!res.ok) throw await res.json().catch(() => ({ title: res.statusText, status: res.status }));
  return res.status === 204 ? null : res.json();
}

// Turns a ProblemDetails / validation problem into one readable sentence.
export function describeError(e) {
  if (e?.errors) return Object.values(e.errors).flat().join(' ');
  return e?.detail || e?.title || 'Something went wrong. Try again.';
}
