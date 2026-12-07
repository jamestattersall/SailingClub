import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';

// Today as yyyy-mm-dd in local time (toISOString would shift it by the time zone).
const pad = n => String(n).padStart(2, '0');
const today = () => { const d = new Date(); return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`; };

// Keys (#/keys): every club key ordered, for Admin and Treasurer. Clicking a key opens its next step just below its row:
// hand it over (once the deposit is paid), record its return, then refund the deposit (GoCardless or by hand).
export const KeysView = defineView('#keys-tpl', () => ({
    items: [], open: true, loading: false, error: '', busy: false,
    deposit: null, depositSaved: null,
    selected: null,   // the key whose actions are open
    form: {}, actionError: '',

    async load() {
      this.loading = true; this.error = '';
      try {
        const [items, settings] = await Promise.all([api(`/keys?open=${this.open}`), api('/keys/settings')]);
        this.items = items; this.deposit = this.depositSaved = settings.keyDeposit;
        if (this.selected && !this.items.some(k => k.keyRequestId === this.selected)) this.selected = null;
      } catch (e) { this.error = describeError(e); }
      finally { this.loading = false; }
    },

    async saveDeposit() {
      this.busy = true; this.error = '';
      try {
        const s = await api('/keys/settings', { method: 'PUT', body: { keyDeposit: this.deposit } });
        this.deposit = this.depositSaved = s.keyDeposit;
        toast('Deposit saved. Keys already ordered keep the deposit they were charged.');
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },

    // Opens a key's actions below its row; clicking the open row again closes them.
    select(k) {
      this.actionError = '';
      if (this.selected === k.keyRequestId) { this.selected = null; return; }
      this.selected = k.keyRequestId;
      this.form = { keyNumber: '', on: today(), method: 'Bacs', reference: '' };
    },

    statusText(k) {
      switch (k.status) {
        case 'Ordered': return k.payment === 'Paid' ? 'Paid: hand over' : k.payment === 'NotInvoiced' ? 'Ordered: not invoiced yet' : 'Ordered: deposit unpaid';
        case 'HandedOver': return 'Handed over';
        case 'Returned': return 'Returned: refund due';
        case 'Refunded': return 'Refunded';
        default: return 'Cancelled';
      }
    },
    statusClass(k) {
      return { Ordered: k.payment === 'Paid' ? 'inprogress' : 'issued', HandedOver: 'active', Returned: 'offered', Refunded: 'paid' }[k.status] ?? 'void';
    },
    paymentText(k) { return { NotInvoiced: 'Not invoiced yet', Unpaid: 'Unpaid', Paid: 'Paid', Void: 'Invoice void' }[k.payment]; },
    refundText(k) {
      if (!k.refundMethod) return '';
      return `${k.refundMethod === 'GoCardless' ? 'through GoCardless' : 'by ' + k.refundMethod}${k.refundReference ? ' (' + k.refundReference + ')' : ''}`;
    },

    // Runs one action on the selected key and puts the updated key in place, so the row stays where it is.
    async act(path, body, ok, confirmText) {
      if (confirmText && !confirm(confirmText)) return;
      this.busy = true; this.actionError = '';
      try {
        const row = await api(`/keys/${this.selected}/${path}`, { method: 'POST', body });
        const at = this.items.findIndex(k => k.keyRequestId === row.keyRequestId);
        if (at >= 0) this.items[at] = row;
        this.form = { keyNumber: '', on: today(), method: 'Bacs', reference: '' };
        toast(ok);
      } catch (e) { this.actionError = describeError(e); }
      finally { this.busy = false; }
    },
    handOver(k) { return this.act('hand-over', { keyNumber: this.form.keyNumber || null, on: this.form.on || null }, `Key handed over to ${k.holder}`); },
    recordReturn(k) { return this.act('return', { on: this.form.on || null }, `Return of ${k.holder}'s key recorded`); },
    cancel(k) {
      const text = k.payment === 'Paid'
        ? `Cancel ${k.holder}'s key order? The deposit is paid, so the key is marked returned and the deposit can then be refunded.`
        : `Cancel ${k.holder}'s key order? Its deposit comes off the invoice.`;
      return this.act('cancel', null, 'Key order cancelled', text);
    },
    refundOnline(k) {
      return this.act('refund-online', null, 'Deposit refunded through GoCardless',
        `Refund ${k.holder}'s deposit of £${k.deposit.toFixed(2)} through GoCardless? It goes back to the account that paid it.`);
    },
    refundByHand(k) {
      return this.act('refund', { method: this.form.method, on: this.form.on || null, reference: this.form.reference || null }, 'Refund recorded');
    }
}));
