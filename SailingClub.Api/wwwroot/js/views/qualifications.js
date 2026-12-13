import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';
import { formRows } from '../formRows.js';

const blank = () => ({ qualificationId: null, name: '', isActive: true });

// Qualifications (#/qualifications, Admin): the list members tick on Account and duties can need.
export const QualificationsView = defineView('#qualifications-tpl', () => ({
    items: [], editing: false, form: blank(), error: '', busy: false,
    async load() { try { this.items = await api('/qualifications'); } catch (e) { this.error = describeError(e); } },
    // The table's rows, with the form just below the qualification being edited (at the top for a new one), so it opens in view.
    rows() { return formRows(this.items, q => q.qualificationId, this.editing ? this.form.qualificationId : undefined); },
    startNew() { this.form = blank(); this.error = ''; this.editing = true; },
    edit(q) { this.form = { qualificationId: q.qualificationId, name: q.name, isActive: q.isActive }; this.error = ''; this.editing = true; },
    async save() {
      this.busy = true; this.error = '';
      try {
        const body = { name: this.form.name, isActive: this.form.isActive };
        if (this.form.qualificationId) await api(`/qualifications/${this.form.qualificationId}`, { method: 'PUT', body });
        else await api('/qualifications', { method: 'POST', body });
        toast('Qualification saved');
        this.editing = false;
        await this.load();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    async remove(q) {
      if (!confirm(`Delete the qualification ${q.name}?`)) return;
      this.error = '';
      try { await api(`/qualifications/${q.qualificationId}`, { method: 'DELETE' }); toast('Qualification deleted'); await this.load(); }
      catch (e) { this.error = describeError(e); }
    }
}));
