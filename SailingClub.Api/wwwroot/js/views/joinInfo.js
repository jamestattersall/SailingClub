import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';

// The membership information page (#/signup), opened by the Join links before the join form (#/signup/apply).
// The picture and paragraph are set on the Membership information screen; the membership types, prices and boat fees
// are the ones the join form uses.
export const JoinInfoView = defineView('#join-info-tpl', () => ({
    page: null, options: null, loading: true, error: '',

    // Who a membership type is for: the Club Office's explanation if it has one, otherwise wording made from its age limits
    // and whether it covers a family.
    whoFor(t) {
      if (t.description) return t.description;
      const ages = t.fromStatePensionAge ? `State Pension age${t.maxAge ? ` to ${t.maxAge}` : ' and over'} (currently ${t.statePensionAge})`
        : t.minAge && t.maxAge ? `Ages ${t.minAge} to ${t.maxAge}`
        : t.minAge ? `Ages ${t.minAge} and over`
        : t.maxAge ? `Ages ${t.maxAge} and under` : '';
      const student = t.allowsStudents && t.maxAge ? ', or in full-time education' : '';
      const family = t.isHousehold ? 'A family living at one address' : '';
      const on = ages && !t.fromStatePensionAge ? ' on 1 January' : '';   // the constitution counts ages on 1 January
      return [family, ages ? ages + on + student : ''].filter(Boolean).join('. ');
    },

    async load() {
      const page = api('/site/join').then(r => { this.page = r; }).catch(() => { this.page = null; });   // the page still works without it
      try { this.options = await api('/signup/options'); }
      catch (e) { this.error = describeError(e); }
      await page;
      this.loading = false;
    }
}));
