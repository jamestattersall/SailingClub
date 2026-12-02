import { defineView } from '../defineView.js';
import { api, upload, describeError } from '../api.js';
import { toast } from '../store.js';
import { loadSite } from '../siteMenu.js';
import { fileSize } from './siteMenuAdmin.js';
import { shrinkPicture } from '../shrinkPicture.js';

// The Home page pictures screen (#/website/pictures): the carousel behind the public home page.
export const CarouselAdminView = defineView('#pictures-tpl', () => ({
    pictures: [], error: '', busy: false,
    form: { id: null, description: '', isVisible: true },
    uploadDescription: '', uploadFile: null, uploadKey: 0, uploadError: '',
    fileSize,

    async load() {
      try { this.pictures = await api('/carousel-images'); }
      catch (e) { this.error = describeError(e); }
    },
    // After any change: reload this screen and the pictures the public site shows.
    async refresh() { await Promise.all([this.load(), loadSite(true)]); },

    edit(p) {
      this.form = { id: p.id, description: p.description, isVisible: p.isVisible };
      this.error = '';
    },
    async save() {
      this.busy = true; this.error = '';
      try {
        await api(`/carousel-images/${this.form.id}`, { method: 'PUT', body: { description: this.form.description, isVisible: this.form.isVisible } });
        toast('Picture saved');
        this.form.id = null;
        await this.refresh();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    async remove(p) {
      if (!confirm(`Delete the picture "${p.description}"? This cannot be undone. To take it off the home page for now, edit it and untick "Show on the website" instead.`)) return;
      this.busy = true; this.error = '';
      try {
        await api(`/carousel-images/${p.id}`, { method: 'DELETE' });
        toast('Picture deleted');
        await this.refresh();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    async move(p, up) {
      this.error = '';
      try { await api(`/carousel-images/${p.id}/move`, { method: 'POST', body: { up } }); await this.refresh(); }
      catch (e) { this.error = describeError(e); }
    },

    pickFile(event) { this.uploadFile = event.target.files[0] ?? null; },
    async uploadPicture() {
      if (!this.uploadFile) { this.uploadError = 'Choose a picture to upload.'; return; }
      this.busy = true; this.uploadError = '';
      try {
        const data = new FormData();
        data.append('file', await shrinkPicture(this.uploadFile));
        data.append('description', this.uploadDescription);
        await upload('/carousel-images', data);
        toast('Picture added');
        this.uploadDescription = ''; this.uploadFile = null; this.uploadKey++;   // a new key gives a fresh, empty file input
        await this.refresh();
      } catch (e) { this.uploadError = describeError(e); }
      finally { this.busy = false; }
    }
}));
