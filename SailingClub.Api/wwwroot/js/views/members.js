import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';

export const MembersView = defineView('#members-tpl', () => ({
    items: [], total: 0, page: 1, pageSize: 25, search: '', status: 'Active', loading: false,
    async load() {
      this.loading = true;
      const q = new URLSearchParams({ page: this.page, pageSize: this.pageSize });
      if (this.search) q.set('search', this.search);
      if (this.status) q.set('status', this.status);
      try { const r = await api(`/members?${q}`); this.items = r.items; this.total = r.total; }
      catch (e) { toast(describeError(e), 'error'); }
      finally { this.loading = false; }
    },
    open(id) { location.hash = `#/as/${id}/me`; }
}));
