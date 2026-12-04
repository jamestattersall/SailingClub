import { defineView } from '../defineView.js';
import { api, ensureCsrf, describeError } from '../api.js';
import { store, toast } from '../store.js';

// Opened from the link in the sign-up email: #/verify?token=...
// Someone joining online chose a password when creating their login, so the link finishes straight away and they go on
// to their membership application. Someone the club signed up chooses their password here first, and their membership
// and invoice are created when they do.
export const VerifyView = defineView('#verify-tpl', () => ({
    busy: true, error: '', info: null, password: '', confirm: '',
    async load() {
      if (!this.token) { this.error = 'This link is incomplete. Open it again from your email.'; this.busy = false; return; }
      try {
        this.info = await api('/signup/verify/check', { method: 'POST', body: { token: this.token } });
        if (!this.info.needsPassword) await this.finish();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    async choose() {
      this.error = '';
      if (this.password !== this.confirm) { this.error = 'The two passwords do not match.'; return; }
      this.busy = true;
      try { await this.finish(); } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    async finish() {
      const body = { token: this.token, password: this.info?.needsPassword ? this.password : null };
      const result = await api('/signup/verify', { method: 'POST', body });
      store.user = { email: result.email, roles: result.roles, hasMember: result.hasMember };
      await ensureCsrf();   // the antiforgery token is bound to the identity we just signed in as
      if (result.hasMember) {
        toast('Welcome to the club! Your invoice is ready.');
        location.hash = '#/me/invoices';
      } else {
        toast('Thank you, your email address is confirmed.');
        location.hash = '#/join';
      }
    }
}), ['token']);
