import { defineView } from '../defineView.js';
import { api } from '../api.js';
import { store, roleHas, homeFor, canBecomeMember } from '../store.js';

// My details (#/me): the parent of a signed-in user's own pages. It draws the top bar and the links down the left, and the
// router shows the chosen child page (Account, My boats, Boat park map, Duties, Invoices, My family) docked beside them. It stays
// mounted while they move between child pages. Staff get the same layout plus Club office; a staff login with no member
// record has only Account (its password), Add membership and Club office.
export const MyDetailsView = defineView('#my-details-tpl', () => ({
    hasFamily: false,

    links() {
      const office = roleHas(store.user, 'Admin', 'Secretary', 'Treasurer') ? [{ href: homeFor(store.user), page: '', label: 'Club office' }] : [];
      if (canBecomeMember(store.user))
        return [{ href: '#/me', page: 'me', label: 'Account' }, { href: '#/join', page: '', label: 'Add membership' }, ...office];
      return [
        { href: '#/me', page: 'me', label: 'Account' },
        { href: '#/me/boats', page: 'meBoats', label: 'My boats' },
        { href: '#/me/boat-park', page: 'boatParkMap', label: 'Boat park map' },
        { href: '#/me/duties', page: 'meDuties', label: 'Duties' },
        { href: '#/me/invoices', page: 'meInvoices', label: 'Invoices' },
        ...(this.hasFamily ? [{ href: '#/me/family', page: 'meFamily', label: 'My family' }] : []),
        ...office
      ];
    },

    async load() {
      if (canBecomeMember(store.user)) return;
      // My family is only listed for members of a family. (The page itself still opens from a bookmark and says so.)
      try { this.hasFamily = !!(await api('/me/profile')).familyName; } catch { this.hasFamily = false; }
    }
}));
