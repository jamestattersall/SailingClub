import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';
import { toast } from '../store.js';

const blank = lastName => ({ firstName: '', lastName: lastName ?? '', dateOfBirth: null, gender: null, email: '', phone: '', emergencyContactName: '', emergencyContactPhone: '', medicalNotes: '' });
const text = v => (typeof v === 'string' && v.trim() ? v.trim() : null);

export const MeFamilyView = defineView('#me-family-tpl', () => ({
    family: null, adding: false, form: blank(), error: '', busy: false, loading: true,

    statusText(s) { return s ?? 'Not renewed yet'; },
    startAdd() { this.form = blank(this.family?.leadLastName); this.error = ''; this.adding = true; },
    async load() {
      try { this.family = await api('/me/family'); } catch (e) { this.error = describeError(e); }
      finally { this.loading = false; }
    },
    async save() {
      this.busy = true; this.error = '';
      const f = this.form;
      try {
        this.family = await api('/me/family/members', {
          method: 'POST',
          body: {
            firstName: f.firstName, lastName: f.lastName, dateOfBirth: f.dateOfBirth || null, gender: f.gender, email: text(f.email), phone: text(f.phone),
            emergencyContactName: text(f.emergencyContactName), emergencyContactPhone: text(f.emergencyContactPhone), medicalNotes: text(f.medicalNotes)
          }
        });
        // The notice says whether their set-password email went (only when an email address was given).
        toast(`${f.firstName} added to your family.${this.family.notice ? ' ' + this.family.notice : ''}`,
          this.family.notice && this.family.notice.includes('could not') ? 'error' : 'ok');
        this.adding = false;
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    }
}));
