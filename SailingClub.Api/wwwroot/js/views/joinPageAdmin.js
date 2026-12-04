import { defineView } from '../defineView.js';
import { api, upload, describeError } from '../api.js';
import { toast } from '../store.js';
import { fileSize } from './siteMenuAdmin.js';
import { shrinkPicture } from '../shrinkPicture.js';

// The Membership information screen (#/website/join): the picture and paragraph on the page the Join links open.
export const JoinPageAdminView = defineView('#join-page-tpl', () => ({
    page: null, form: { text: '', pictureDescription: '' }, preview: false, error: '', busy: false,
    uploadDescription: '', uploadFile: null, uploadKey: 0, uploadError: '',
    fileSize,

    apply(p) {
      this.page = p;
      this.form = { text: p.text, pictureDescription: p.pictureDescription };
    },
    async load() {
      try { this.apply(await api('/join-page')); }
      catch (e) { this.error = describeError(e); }
    },
    async save() {
      this.busy = true; this.error = '';
      try { this.apply(await api('/join-page', { method: 'PUT', body: this.form })); toast('Membership information saved'); }
      catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },

    pickFile(event) { this.uploadFile = event.target.files[0] ?? null; },
    async uploadPicture() {
      if (!this.uploadFile) { this.uploadError = 'Choose a picture to upload.'; return; }
      this.busy = true; this.uploadError = '';
      try {
        const data = new FormData();
        data.append('file', await shrinkPicture(this.uploadFile));
        data.append('description', this.uploadDescription);
        this.apply(await upload('/join-page/picture', data));
        toast('Picture replaced');
        this.uploadDescription = ''; this.uploadFile = null; this.uploadKey++;   // a new key gives a fresh, empty file input
      } catch (e) { this.uploadError = describeError(e); }
      finally { this.busy = false; }
    },
    async removePicture() {
      if (!confirm('Take the picture off the membership information page?')) return;
      this.busy = true; this.error = '';
      try { this.apply(await api('/join-page/picture', { method: 'DELETE' })); toast('Picture removed'); }
      catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    }
}));
