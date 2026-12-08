import { defineView } from '../defineView.js';
import { api, ensureCsrf, describeError } from '../api.js';
import { store, roleHas, toast } from '../store.js';

// Joining online, step 2 (#/join): signed in with a confirmed login, the person chooses whether to ask the boat park
// manager for a space before joining. Either way the membership application comes next (#/join/apply).
// Also "Become a member" for a staff login with no member record: if a member record already has its email address it is
// offered to link that instead (existing), since applying again would make a second record for the same person.
export const JoinChoiceView = defineView('#join-choice-tpl', () => ({
    status: null, existing: null, error: '', busy: false,
    staff() { return roleHas(store.user, 'Admin', 'Secretary', 'Treasurer'); },
    async load() {
      try {
        if (this.staff()) this.existing = await api('/join/existing');
        this.status = await api('/join');
      }
      catch (e) { this.error = describeError(e); }
    },
    async link() {
      this.busy = true; this.error = '';
      try {
        await api('/join/link', { method: 'POST' });
        store.user = await api('/auth/me');   // now a member too (hasMember, and the Member role)
        await ensureCsrf();
        toast('Your member record is linked to your login.');
        location.hash = '#/home';
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    }
}));
