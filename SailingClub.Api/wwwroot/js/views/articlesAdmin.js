import { defineView } from '../defineView.js';
import { api, upload, describeError } from '../api.js';
import { toast } from '../store.js';
import { fileSize } from './siteMenuAdmin.js';
import { shrinkPicture } from '../shrinkPicture.js';
import { formRows } from '../formRows.js';

// The Articles screen (#/website/articles): documents written in the app, each with an optional title and sections (a
// sub-title, text and an optional picture). A menu item shows one (Website menus, "Show an article"), either with every
// section open or FAQ style. The title, layout and sections are saved together; a section's picture uploads straight
// away, once the section has been saved.

let nextKey = 1;   // a key for each section on screen, so Vue keeps inputs with their section when sections move
const blankSection = () => ({ key: nextKey++, id: null, subtitle: '', body: '', pictureUrl: null, pictureDescription: '',
  pictureFileName: null, pictureSize: 0, uploadDescription: '', uploadFile: null, uploadKey: 0, uploadError: '' });
const toForm = a => ({
  id: a.id, title: a.title, layout: a.layout, usedBy: a.usedBy,
  sections: a.sections.map(s => ({ ...blankSection(), ...s }))
});

export const ArticlesAdminView = defineView('#articles-tpl', () => ({
    articles: [], error: '', busy: false,
    editing: false, form: null, preview: false, savedAs: '',
    // What Save would send, to tell whether there are unsaved changes.
    snapshot() { const f = this.form; return JSON.stringify([f.title, f.layout, f.sections.map(s => [s.id, s.subtitle, s.body, s.pictureDescription])]); },
    dirty() { return !!this.form && this.snapshot() !== this.savedAs; },
    fileSize,

    async load() {
      try { this.articles = await api('/articles'); }
      catch (e) { this.error = describeError(e); }
    },
    // The table's rows, with the article being edited just below its row (at the top for a new one), so it opens in view.
    rows() { return formRows(this.articles, a => a.id, this.editing && this.form ? this.form.id : undefined); },
    name(a) { return a.title || 'Untitled article ' + a.id; },
    layoutText(layout) { return layout === 'Collapsed' ? 'Sub-titles only (FAQ)' : 'All sections open'; },

    leaveOk() { return !this.dirty() || confirm('Leave this article without saving? Changes since you last saved will be lost.'); },
    startNew() {
      if (!this.leaveOk()) return;
      this.form = { id: null, title: '', layout: 'Expanded', usedBy: 0, sections: [blankSection()] };
      this.savedAs = this.snapshot();
      this.error = ''; this.preview = false; this.editing = true;
    },
    async edit(a) {
      if (!this.leaveOk()) return;
      this.error = '';
      try { this.form = toForm(await api(`/articles/${a.id}`)); this.savedAs = this.snapshot(); this.preview = false; this.editing = true; }
      catch (e) { this.error = describeError(e); }
    },
    close() {
      if (!this.leaveOk()) return;
      this.editing = false; this.form = null;
    },

    // ---- Sections
    addSection() { this.form.sections.push(blankSection()); },
    moveSection(n, by) {
      const list = this.form.sections, to = n + by;
      if (to < 0 || to >= list.length) return;
      [list[n], list[to]] = [list[to], list[n]];
    },
    removeSection(n) {
      const s = this.form.sections[n];
      const what = s.subtitle ? `the section "${s.subtitle}"` : 'this section';
      if (!confirm(`Remove ${what}${s.pictureUrl ? ' and its picture' : ''}? It is deleted when you save.`)) return;
      this.form.sections.splice(n, 1);
    },

    async save() {
      this.busy = true; this.error = '';
      const f = this.form;
      const body = {
        title: f.title, layout: f.layout,
        sections: f.sections.map(s => ({ id: s.id, subtitle: s.subtitle, body: s.body, pictureDescription: s.pictureDescription }))
      };
      try {
        const saved = f.id ? await api(`/articles/${f.id}`, { method: 'PUT', body }) : await api('/articles', { method: 'POST', body });
        this.form = toForm(saved);   // new sections now have ids, so pictures can be added to them
        this.savedAs = this.snapshot();
        toast('Article saved');
        await this.load();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    async remove() {
      if (!confirm(`Delete the article "${this.name(this.form)}" and all its pictures?`)) return;
      this.busy = true; this.error = '';
      try {
        await api(`/articles/${this.form.id}`, { method: 'DELETE' });
        toast('Article deleted');
        this.editing = false; this.form = null;
        await this.load();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },

    // ---- Pictures (saved straight away; the rest of the form keeps any unsaved changes)
    pickFile(s, event) { s.uploadFile = event.target.files[0] ?? null; },
    applyPicture(s, r) {
      Object.assign(s, { pictureUrl: r.pictureUrl, pictureDescription: r.pictureDescription, pictureFileName: r.pictureFileName, pictureSize: r.pictureSize });
    },
    async uploadPicture(s) {
      if (!s.uploadFile) { s.uploadError = 'Choose a picture to upload.'; return; }
      this.busy = true; s.uploadError = '';
      try {
        const data = new FormData();
        data.append('file', await shrinkPicture(s.uploadFile));
        data.append('description', s.uploadDescription);
        this.applyPicture(s, await upload(`/articles/${this.form.id}/sections/${s.id}/picture`, data));
        toast('Picture saved');
        s.uploadDescription = ''; s.uploadFile = null; s.uploadKey++;   // a new key gives a fresh, empty file input
      } catch (e) { s.uploadError = describeError(e); }
      finally { this.busy = false; }
    },
    async removePicture(s) {
      if (!confirm('Remove this picture? It is deleted straight away.')) return;
      this.busy = true; s.uploadError = '';
      try { this.applyPicture(s, await api(`/articles/${this.form.id}/sections/${s.id}/picture`, { method: 'DELETE' })); toast('Picture removed'); }
      catch (e) { s.uploadError = describeError(e); }
      finally { this.busy = false; }
    }
}));
