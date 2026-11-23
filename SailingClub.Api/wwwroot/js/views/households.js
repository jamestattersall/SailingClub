import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';

export const HouseholdsView = defineView('#households-tpl', () => ({
    items: [], total: 0, page: 1, pageSize: 25, search: '', loading: false,
    async load() {
      this.loading = true;
      const q = new URLSearchParams({ page: this.page, pageSize: this.pageSize });
      if (this.search) q.set('search', this.search);
      try { const r = await api(`/households?${q}`); this.items = r.items; this.total = r.total; }
      catch (e) { toast(describeError(e), 'error'); }
      finally { this.loading = false; }
    },
    open(id) { location.hash = `#/households/${id}`; }
}));
