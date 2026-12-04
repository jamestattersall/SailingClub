import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';

// "Forgot your password?" from the sign-in page. The server emails a link to #/set-password if the address has a login,
// and answers the same either way, so this page never says whether it does.
export const ForgotPasswordView = defineView('#forgot-password-tpl', () => ({
    email: '', error: '', busy: false, sent: false,
    async send() {
      this.busy = true; this.error = '';
      try {
        await api('/auth/forgot-password', { method: 'POST', body: { email: this.email.trim() } });
        this.sent = true;
      } catch (e) {
        this.error = e?.status === 429 ? 'Too many requests. Wait ten minutes and try again.' : describeError(e);
      }
      finally { this.busy = false; }
    }
}));
