import { defineView } from '../defineView.js';
import { api, ensureCsrf, describeError } from '../api.js';
import { store, toast } from '../store.js';

// Opened from the link in the confirmation email: #/verify?token=...
export const VerifyView = defineView('#verify-tpl', () => ({
    busy: true, error: '',
    async load() {
      if (!this.token) { this.error = 'This link is incomplete. Open it again from your email.'; this.busy = false; return; }
      try {
        const result = await api('/signup/verify', { method: 'POST', body: { token: this.token } });
        store.user = { email: result.email, roles: result.roles };
        await ensureCsrf();   // the antiforgery token is bound to the identity we just signed in as
        toast('Email confirmed. Welcome! Your invoice is ready.');
        location.hash = '#/me/invoices';
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    }
}), ['token']);
