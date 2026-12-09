import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';
import { formRows } from '../formRows.js';

const blank = () => ({ discountCategoryId: null, name: '', kind: 'Fixed', amount: null, isActive: true });

export const DiscountsView = defineView('#discounts-tpl', () => ({
    items: [], editing: false, form: blank(), error: '', busy: false,
    async load() { try { this.items = await api('/discounts'); } catch (e) { this.error = describeError(e); } },
    // The table's rows, with the form just below the discount being edited (at the top for a new one), so it opens in view.
    rows() { return formRows(this.items, d => d.discountCategoryId, this.editing ? this.form.discountCategoryId : undefined); },
    startNew() { this.form = blank(); this.error = ''; this.editing = true; },
    edit(d) { this.form = { ...d }; this.error = ''; this.editing = true; },
    async save() {
      this.busy = true; this.error = '';
      try {
        const body = { name: this.form.name, kind: this.form.kind, amount: this.form.amount, isActive: this.form.isActive };
        if (this.form.discountCategoryId) await api(`/discounts/${this.form.discountCategoryId}`, { method: 'PUT', body });
        else await api('/discounts', { method: 'POST', body });
        toast('Discount saved');
        this.editing = false;
        await this.load();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    }
}));
