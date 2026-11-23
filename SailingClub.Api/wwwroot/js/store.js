import { reactive } from 'vue';
// actAs: when an Admin opens a member's portal pages, the member they are acting for (id and name).
export const store = reactive({ user: null, toast: { msg: '', kind: 'ok' }, actAs: null, actAsName: '' });
let timer;
export function toast(msg, kind = 'ok') {
  store.toast = { msg, kind };
  clearTimeout(timer);
  timer = setTimeout(() => (store.toast.msg = ''), 4000);
}

export const roleHas = (user, ...roles) => (user?.roles ?? []).some(r => roles.includes(r));

// Where each kind of user lands after signing in.
export function homeFor(user) {
  if (roleHas(user, 'Admin', 'Secretary')) return '#/members';
  if (roleHas(user, 'Treasurer')) return '#/invoices';
  return '#/me';
}
