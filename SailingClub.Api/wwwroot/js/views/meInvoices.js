import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';

export const MeInvoicesView = defineView('#me-invoices-tpl', () => ({
    items: [], detail: null, error: '', loading: false,
    async load() {
      this.loading = true;
      try { this.items = await api('/me/invoices'); } catch (e) { this.error = describeError(e); }
      finally { this.loading = false; }
    },
    async select(id) {
      this.error = '';
      try { this.detail = await api(`/me/invoices/${id}`); } catch (e) { this.error = describeError(e); }
    }
}));
