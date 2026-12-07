import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';

// Donations (#/donations): every donation in a date range, for Admin and Treasurer, with a CSV for the Gift Aid claim.
// The range starts as the current tax year (the server's default); the dates come back as yyyy-mm-dd strings.
export const DonationsView = defineView('#donations-tpl', () => ({
    report: null, from: '', to: '', show: 'All', loading: false, error: '',

    query() {
      const q = new URLSearchParams({ show: this.show });
      if (this.from) q.set('from', this.from);
      if (this.to) q.set('to', this.to);
      return q.toString();
    },
    // A plain link: the browser downloads the file with the sign-in cookie (a GET, so no anti-forgery token is needed).
    exportUrl() { return `/api/donations/export?${this.query()}`; },

    async load() {
      this.loading = true; this.error = '';
      try {
        this.report = await api(`/donations?${this.query()}`);
        this.from = this.report.from; this.to = this.report.to;
      } catch (e) { this.error = describeError(e); }
      finally { this.loading = false; }
    },

    statusText(d) { return { Paid: 'Paid', Void: 'Cancelled', NotInvoiced: 'Not invoiced yet' }[d.payment] ?? 'Unpaid'; },
    statusClass(d) { return { Paid: 'paid', Void: 'void' }[d.payment] ?? 'issued'; },
    address(d) { return [d.giftAidAddress, d.giftAidPostcode].filter(Boolean).join(', '); }
}));
