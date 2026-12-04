import { defineView } from '../defineView.js';
import { api } from '../api.js';

// My details (#/me): the parent of a member's own pages. It draws the top bar and the links down the left, and the
// router shows the chosen child page (Account, My boats, Boat park map, Duties, Invoices, My family) docked beside them. It stays mounted
// while the member moves between child pages. Staff see only the child page, inside the club office layout.
export const MyDetailsView = defineView('#my-details-tpl', () => ({
    hasFamily: false,

    links() {
      return [
        { href: '#/me', page: 'me', label: 'Account' },
        { href: '#/me/boats', page: 'meBoats', label: 'My boats' },
        { href: '#/me/boat-park', page: 'boatParkMap', label: 'Boat park map' },
        { href: '#/me/duties', page: 'meDuties', label: 'Duties' },
        { href: '#/me/invoices', page: 'meInvoices', label: 'Invoices' },
        ...(this.hasFamily ? [{ href: '#/me/family', page: 'meFamily', label: 'My family' }] : [])
      ];
    },

    async load() {
      if (!this.memberOnly()) return;
      // My family is only listed for members of a family. (The page itself still opens from a bookmark and says so.)
      try { this.hasFamily = !!(await api('/me/profile')).familyName; } catch { this.hasFamily = false; }
    }
}));
