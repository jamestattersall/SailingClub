import { defineView } from '../defineView.js';
import { api, describeError } from '../api.js';

// Joining online, step 2 (#/join): signed in with a confirmed login, the person chooses whether to ask the boat park
// manager for a space before joining. Either way the membership application comes next (#/join/apply).
export const JoinChoiceView = defineView('#join-choice-tpl', () => ({
    status: null, error: '',
    async load() {
      try { this.status = await api('/join'); }
      catch (e) { this.error = describeError(e); }
    }
}));
