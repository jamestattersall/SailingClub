import { reactive } from 'vue';
// actAs: when an Admin opens a member's portal pages, the member they are acting for (id and name).
// user: { email, roles, hasMember } from /auth/me. hasMember is false for a login made online whose membership application
// has not been sent yet.
export const store = reactive({ user: null, toast: { msg: '', kind: 'ok' }, actAs: null, actAsName: '' });
let timer;
export function toast(msg, kind = 'ok') {
  store.toast = { msg, kind };
  clearTimeout(timer);
  timer = setTimeout(() => (store.toast.msg = ''), 4000);
}

export const roleHas = (user, ...roles) => (user?.roles ?? []).some(r => roles.includes(r));

// A member's login (no staff role) that has not applied to join yet: it goes to the joining pages instead of My details.
export const stillJoining = user => !!user && user.hasMember === false && roleHas(user, 'Member') && !roleHas(user, 'Admin', 'Secretary', 'Treasurer');

// A staff login (Admin, Secretary, Treasurer) not linked to a member record: "Become a member" in the club office opens the
// joining pages for it, where it can link the member record with its email address or fill in the membership application.
export const canBecomeMember = user => !!user && user.hasMember === false && roleHas(user, 'Admin', 'Secretary', 'Treasurer');

// A signed-in user's own account page (their details and password), whatever their role.
export const accountLink = '#/me';

// Where each kind of user lands after signing in (staff go to the club office).
export function homeFor(user) {
  if (roleHas(user, 'Admin', 'Secretary')) return '#/members';
  if (roleHas(user, 'Treasurer')) return '#/invoices';
  if (stillJoining(user)) return '#/join';
  return '#/me';
}
