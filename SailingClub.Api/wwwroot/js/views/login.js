import { defineView } from '../defineView.js';
import { api, ensureCsrf, describeError } from '../api.js';
import { store, homeFor } from '../store.js';

export const LoginView = defineView('#login-tpl', () => ({
    email: '', password: '', remember: false, error: '', busy: false,
    async submit() {
      this.busy = true; this.error = '';
      try {
        store.user = await api('/auth/login', { method: 'POST', body: { email: this.email, password: this.password, remember: this.remember } });
        await ensureCsrf();
        location.hash = homeFor(store.user);
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    }
}));
