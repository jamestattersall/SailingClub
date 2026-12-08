import { defineView } from '../defineView.js';
import { api, ensureCsrf, describeError } from '../api.js';
import { store, toast } from '../store.js';

// "Forgot your password?" from the sign-in page. The server emails a link to #/set-password if the address has a login,
// with a six-digit code to type here instead, and answers the same either way, so this page never says whether it does.
// A right code gives the same token the link carries; the new password is then chosen here.
export const ForgotPasswordView = defineView('#forgot-password-tpl', () => ({
    email: '', error: '', busy: false, sent: false,
    code: '', token: '', password: '', confirm: '',
    async send() {
      this.busy = true; this.error = '';
      try {
        await api('/auth/forgot-password', { method: 'POST', body: { email: this.email.trim() } });
        this.sent = true; this.code = '';
      } catch (e) {
        this.error = e?.status === 429 ? 'Too many requests. Wait ten minutes and try again.' : describeError(e);
      }
      finally { this.busy = false; }
    },
    async checkCode() {
      this.busy = true; this.error = '';
      try {
        const result = await api('/auth/reset-code', { method: 'POST', body: { email: this.email.trim(), code: this.code } });
        this.token = result.token;
      } catch (e) {
        this.error = e?.status === 429 ? 'Too many tries. Wait ten minutes and try again.' : describeError(e);
      }
      finally { this.busy = false; }
    },
    async save() {
      this.error = '';
      if (this.password !== this.confirm) { this.error = 'The two passwords do not match.'; return; }
      this.busy = true;
      try {
        const result = await api('/auth/set-password', { method: 'POST', body: { email: this.email.trim(), token: this.token, password: this.password } });
        store.user = result;
        await ensureCsrf();   // the antiforgery token is bound to the identity we just signed in as
        toast('Password saved. Welcome back!');
        location.hash = result.hasMember ? '#/me' : '#/home';
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    again() { this.sent = false; this.token = ''; this.code = ''; this.error = ''; }
}));
