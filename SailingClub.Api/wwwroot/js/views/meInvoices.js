import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast, roleHas } from '../store.js';

// GoCardless sends the member back to /?paid={invoiceId}#/me/invoices. Read that once, then tidy the address bar.
function takeReturnedInvoice() {
  const params = new URLSearchParams(location.search);
  const id = Number(params.get('paid'));
  if (!params.has('paid')) return null;
  history.replaceState(null, '', location.pathname + location.hash);
  return id || null;
}

export const MeInvoicesView = defineView('#me-invoices-tpl', () => ({
    items: [], detail: null, error: '', loading: false, paying: false,
    voiding: false, voidReason: '', busy: false,
    async load() {
      this.loading = true;
      const returned = takeReturnedInvoice();
      try { this.items = await api('/me/invoices'); } catch (e) { this.error = describeError(e); }
      finally { this.loading = false; }
      if (returned) {
        toast('Thank you. Your payment is being processed, and the invoice will show as paid once the money arrives.');
        await this.select(returned);
      }
    },
    // Opens an invoice's details just below its row; clicking the row again closes them (Pay now keeps them open).
    async select(id, keepOpen = false) {
      this.error = ''; this.voiding = false; this.voidReason = '';
      if (!keepOpen && this.detail?.invoiceId === id) { this.detail = null; return; }
      try { this.detail = await api(`/me/invoices/${id}`); } catch (e) { this.error = describeError(e); }
    },
    // Issued (or part paid) and still owing, with no online payment already on its way, seen by the member themselves
    // rather than by staff acting for them.
    payable(i) {
      return !this.store.actAs && !i.onlinePaymentPending && i.balance > 0 && (i.status === 'Issued' || i.status === 'PartPaid');
    },
    // An Admin acting for the member can void an invoice with nothing paid on it (the same rule as the Invoices screen).
    canVoid() {
      return !!this.store.actAs && roleHas(this.store.user, 'Admin') && !this.detail.onlinePaymentPending
        && this.detail.status === 'Issued' && this.detail.payments.length === 0;
    },
    async voidInvoice() {
      if (!this.voidReason.trim()) { this.error = 'Say why the invoice is being voided.'; return; }
      this.busy = true; this.error = '';
      try {
        const d = await api(`/invoices/${this.detail.invoiceId}/void`, { method: 'POST', body: { reason: this.voidReason } });
        // Update the row in place, not by reloading: a family's invoice leaves this member's list once their membership is off it.
        this.detail = d; this.voiding = false; this.voidReason = '';
        const row = this.items.find(i => i.invoiceId === d.invoiceId);
        if (row) Object.assign(row, { status: d.status, total: d.total, paid: d.paid, balance: d.balance, onlinePaymentPending: false });
        toast('Invoice voided');
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    // Shows the invoice's details with its payment button, as clicking the row does, and brings them into view.
    async payNow(id) {
      await this.select(id, true);
      this.$nextTick(() => document.querySelector('.detail')?.scrollIntoView({ behavior: 'smooth', block: 'start' }));
    },
    // Off to GoCardless's pages; they send the member back here when done.
    async payOnline() {
      this.paying = true; this.error = '';
      try {
        const r = await api(`/me/invoices/${this.detail.invoiceId}/gocardless`, { method: 'POST' });
        location.href = r.redirectUrl;
      } catch (e) { this.error = describeError(e); this.paying = false; }
    }
}));
