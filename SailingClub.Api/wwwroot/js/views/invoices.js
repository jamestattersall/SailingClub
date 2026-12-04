import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';

const today = () => new Date().toISOString().slice(0, 10);

export const InvoicesView = defineView('#invoices-tpl', () => ({
    items: [], total: 0, page: 1, filter: '', loading: false, detail: null, error: '', busy: false,
    discounts: [], discountId: '', voiding: false, voidReason: '',
    payment: { paidOn: today(), amount: null, method: 'Bacs', reference: '' },

    // Open invoices with nothing paid on them can be adjusted or voided; anything with money in cannot.
    // While a GoCardless payment is on its way, the invoice is left alone.
    canPay() { return this.detail && !this.detail.onlinePaymentPending && this.detail.balance > 0 && ['Issued', 'PartPaid'].includes(this.detail.status); },
    canAdjust() { return this.detail && !this.detail.onlinePaymentPending && ['Issued', 'PartPaid'].includes(this.detail.status); },
    canVoid() { return this.detail && !this.detail.onlinePaymentPending && ['Issued'].includes(this.detail.status) && this.detail.payments.length === 0; },
    hasDiscount() { return !!this.detail?.lines.some(l => l.amount < 0); },

    async load() {
      this.loading = true;
      const q = new URLSearchParams({ page: this.page });
      if (this.filter === 'overdue') q.set('overdue', 'true'); else if (this.filter) q.set('status', this.filter);
      try {
        const r = await api(`/invoices?${q}`); this.items = r.items; this.total = r.total;
        if (!this.discounts.length) this.discounts = (await api('/discounts')).filter(d => d.isActive);
      } catch (e) { toast(describeError(e), 'error'); }
      finally { this.loading = false; }
    },
    show(d) {
      this.detail = d; this.payment.amount = d.balance;
      this.voiding = false; this.voidReason = ''; this.discountId = '';
    },
    // Opens the invoice's details just below its row; clicking the open row again closes them.
    async select(id) {
      this.error = '';
      if (this.detail?.invoiceId === id) { this.detail = null; return; }
      try { this.show(await api(`/invoices/${id}`)); } catch (e) { toast(describeError(e), 'error'); }
    },
    // After a payment, discount or void: update that invoice's row in place rather than reloading the list, so the row
    // (and its details) stay put even if it no longer matches the filter. The next load tidies the list.
    async run(fn, ok) {
      this.busy = true; this.error = '';
      try {
        const d = await fn();
        this.show(d);
        const row = this.items.find(i => i.invoiceId === d.invoiceId);
        if (row) Object.assign(row, { status: d.status, total: d.total, paid: d.paid, balance: d.balance, onlinePaymentPending: d.onlinePaymentPending });
        if (ok) toast(ok);
      }
      catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    pay() {
      return this.run(() => api(`/invoices/${this.detail.invoiceId}/payments`, { method: 'POST', body: this.payment }), 'Payment recorded')
        .then(() => { this.payment = { paidOn: today(), amount: this.detail.balance, method: 'Bacs', reference: '' }; });
    },
    applyDiscount() {
      if (!this.discountId) return;
      return this.run(() => api(`/invoices/${this.detail.invoiceId}/discounts`, { method: 'POST', body: { discountCategoryId: Number(this.discountId) } }), 'Discount applied');
    },
    removeDiscount() {
      return this.run(() => api(`/invoices/${this.detail.invoiceId}/discounts`, { method: 'DELETE' }), 'Discount removed');
    },
    voidInvoice() {
      if (!this.voidReason.trim()) { this.error = 'Say why the invoice is being voided.'; return; }
      return this.run(() => api(`/invoices/${this.detail.invoiceId}/void`, { method: 'POST', body: { reason: this.voidReason } }), 'Invoice voided');
    }
}));
