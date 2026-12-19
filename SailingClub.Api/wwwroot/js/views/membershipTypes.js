import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';
import { formRows } from '../formRows.js';

const blank = () => ({ membershipTypeId: null, name: '', annualFee: 0, minAge: '', maxAge: '', fromStatePensionAge: false, statePensionAge: null, allowsStudents: false, isHousehold: false, isActive: true, memberships: 0, description: '' });
const age = v => (v === '' || v === null || v === undefined ? null : Number(v));
// "State Pension age and over (currently 66 years and 4 months)". The current age comes from the server; a new type has none yet.
const pensionWording = (t, max) =>
  `State Pension age${max != null ? ` to ${max}` : ' and over'}${t.statePensionAge ? ` (currently ${t.statePensionAge})` : ''}`;

// The Membership types screen (#/membership-types): names, annual fees, age limits, family and availability.
export const MembershipTypesView = defineView('#membership-types-tpl', () => ({
    items: [], editing: false, form: blank(), error: '', busy: false,

    // Who a type is for, as the membership information page says it: the explanation if there is one, otherwise wording
    // made from its age limits and whether it covers a family.
    whoFor(t) {
      if (t.description) return t.description;
      return this.madeUpWording(t);
    },
    madeUpWording(t) {
      if (t.fromStatePensionAge) return [t.isHousehold ? 'A family living at one address' : '', pensionWording(t, age(t.maxAge))].filter(Boolean).join('. ');
      const min = age(t.minAge), max = age(t.maxAge);   // the form holds '' for "no limit"
      const ages = min != null && max != null ? `Ages ${min} to ${max}`
        : min != null ? `Ages ${min} and over`
        : max != null ? `Ages ${max} and under` : '';
      const student = t.allowsStudents && max != null ? ', or in full-time education' : '';
      return [t.isHousehold ? 'A family living at one address' : '', ages ? ages + ' on 1 January' + student : ''].filter(Boolean).join('. ') || 'Anyone';
    },

    async load() { try { this.items = await api('/membership-types'); } catch (e) { this.error = describeError(e); } },
    // The table's rows, with the form just below the type being edited (at the top for a new one), so it opens in view.
    rows() { return formRows(this.items, t => t.membershipTypeId, this.editing ? this.form.membershipTypeId : undefined); },
    startNew() { this.form = blank(); this.error = ''; this.editing = true; },
    edit(t) { this.form = { ...t, minAge: t.minAge ?? '', maxAge: t.maxAge ?? '', description: t.description ?? '' }; this.error = ''; this.editing = true; },
    async save() {
      this.busy = true; this.error = '';
      try {
        const f = this.form;
        const body = { name: f.name, annualFee: f.annualFee, minAge: f.fromStatePensionAge ? null : age(f.minAge), maxAge: age(f.maxAge), fromStatePensionAge: f.fromStatePensionAge,
          allowsStudents: age(f.maxAge) != null && f.allowsStudents, isHousehold: f.isHousehold, isActive: f.isActive,
          description: f.description.trim() || null };
        if (f.membershipTypeId) await api(`/membership-types/${f.membershipTypeId}`, { method: 'PUT', body });
        else await api('/membership-types', { method: 'POST', body });
        toast('Membership type saved');
        this.editing = false;
        await this.load();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    }
}));
