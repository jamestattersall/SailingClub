import { defineView } from '../defineView.js';
import { api, upload, describeError } from '../api.js';
import { toast } from '../store.js';
import { loadSite } from '../siteMenu.js';
import { loadOfficeMenu } from '../officeMenu.js';

const MAX_TOP = 4;     // menus along the top, beside the logo (the server checks too)
const MAX_DEPTH = 4;   // a top-level menu and three levels below it

const blank = (parentId = null, placement = 'Top') => ({
  id: null, parentId, label: '', placement, isVisible: true, kind: 'Page', url: '', siteDocumentId: null, articleId: null, content: '', showOnHomePage: false,
  membersOnly: false
});
const byOrder = (a, b) => a.sortOrder - b.sortOrder || a.id - b.id;

export function fileSize(bytes) {
  if (bytes < 1024) return `${bytes} bytes`;
  if (bytes < 1024 * 1024) return `${Math.round(bytes / 1024)} KB`;
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
}

export const SiteMenuAdminView = defineView('#site-menu-tpl', () => ({
    items: [], docs: [], articles: [], error: '', busy: false,
    editing: false, form: blank(), preview: false,
    uploadTitle: '', uploadFile: null, uploadKey: 0, uploadError: '',
    placements: [
      { value: 'Top', title: `Along the top, beside the logo (up to ${MAX_TOP})` },
      { value: 'Left', title: 'Toolbar down the left of the home page' },
      { value: 'Office', title: 'Club office menu (the side panel here)' }
    ],
    fileSize,

    async load() {
      try { [this.items, this.docs, this.articles] = await Promise.all([api('/site-menu'), api('/site-documents'), api('/articles')]); }
      catch (e) { this.error = describeError(e); }
    },
    // After any change: reload this screen, the menus the public site shows and the club office menu.
    async refresh() { await Promise.all([this.load(), loadSite(true), loadOfficeMenu()]); },

    // Which items are open in the tree, by id. Everything starts closed, so only the top-level menu names show.
    expanded: {},
    isOpen(item) { return this.expanded[item.id] ?? false; },
    toggle(r) { this.expanded[r.item.id] = !r.open; },

    // The menu tree for one placement, flattened in display order, with each row's depth (0 = top level). Only the rows
    // inside open items are included, unless all = true (as the "Goes in" list needs).
    rows(placement, all = false) {
      const out = [];
      const children = parentId =>
        this.items.filter(i => i.parentId === parentId && (parentId !== null || i.placement === placement)).sort(byOrder);
      const walk = (parentId, depth, parentShown) => {
        const kids = children(parentId);
        kids.forEach((item, n) => {
          const shown = parentShown && item.isVisible;
          const hasKids = depth < MAX_DEPTH && children(item.id).length > 0;
          const open = hasKids && this.isOpen(item);
          out.push({ item, depth, shown, hasKids, open, first: n === 0, last: n === kids.length - 1 });
          if (hasKids && (all || open)) walk(item.id, depth + 1, shown);
        });
      };
      walk(null, 0, true);
      return out;
    },
    // The rows of one placement's table, with the form among them where it was opened (formAt), so it opens in view.
    tableRows(placement) {
      const out = this.rows(placement).map(r => ({ ...r, key: 'item-' + r.item.id }));
      const at = this.formAt;
      if (!this.editing || !at || at.placement !== placement) return out;
      const i = at.below == null ? -1 : out.findIndex(r => r.item.id === at.below);
      out.splice(i + 1, 0, { key: 'form', form: true });
      return out;
    },
    // Where the form opens: the table (placement) and the row it goes just below (null: the top of the table). Set when it
    // opens, so it stays put while "Goes in" is changed.
    formAt: null,
    placementOf(id) {
      let item = this.items.find(i => i.id === id);
      while (item?.parentId != null) item = this.items.find(i => i.id === item.parentId);
      return item?.placement ?? 'Top';
    },
    hasFormIn(placement) { return this.editing && this.formAt?.placement === placement; },
    topCount() { return this.items.filter(i => i.parentId === null && i.placement === 'Top' && i.isVisible).length; },
    canAddChild(r) { return r.depth < MAX_DEPTH - 1; },

    // Menus the item being edited can go inside: not itself, nothing below it, and not already at the deepest level.
    parentOptions() {
      const out = [];
      for (const p of this.placements) {
        let skipBelow = null;
        for (const r of this.rows(p.value, true)) {
          if (skipBelow !== null && r.depth > skipBelow) continue;
          skipBelow = null;
          if (this.form.id !== null && r.item.id === this.form.id) { skipBelow = r.depth; continue; }
          if (r.depth >= MAX_DEPTH - 1) continue;
          const where = r.depth === 0 ? { Top: ' (top)', Left: ' (left)', Office: ' (club office)' }[p.value] : '';
          out.push({ id: r.item.id, text: '— '.repeat(r.depth) + r.item.label + where });
        }
      }
      return out;
    },

    kindText(item) {
      switch (item.kind) {
        case 'None': return 'Opens its sub-menu';
        case 'Page': return 'Shows a page of text';
        case 'Url': return item.url;
        case 'Document': return 'Opens ' + (this.docs.find(d => d.id === item.siteDocumentId)?.title ?? 'a document');
        case 'Article': return 'Shows ' + (this.articleName(this.articles.find(a => a.id === item.articleId)) ?? 'an article');
        default: return '';
      }
    },
    // Where the item being edited will sit: the club office menu only goes to pages of the app, or opens its sub-items.
    formPlacement() { return this.form.parentId === null ? this.form.placement : this.placementOf(this.form.parentId); },
    inOffice() { return this.formPlacement() === 'Office'; },
    articleName(a) { return a ? (a.title || 'Untitled article ' + a.id) : null; },
    shownText(r) { return !r.item.isVisible ? 'Hidden' : r.shown ? 'Shown' : 'Hidden by its menu'; },

    startNew(parentId, placement) {
      if (parentId !== null) this.expanded[parentId] = true;   // open the parent, so the new sub-item shows once saved
      this.form = blank(parentId, placement);
      if (this.inOffice()) { this.form.kind = 'Url'; this.form.url = '#/'; }
      // A new sub-item's form opens below its parent; a new menu's at the top of its table.
      this.formAt = { placement: parentId === null ? placement : this.placementOf(parentId), below: parentId };
      this.error = ''; this.preview = false; this.editing = true;
    },
    edit(item) {
      this.form = { ...item, url: item.url ?? '', content: item.content ?? '' };
      this.formAt = { placement: this.placementOf(item.id), below: item.id };
      this.error = ''; this.preview = false; this.editing = true;
    },
    async save() {
      this.busy = true; this.error = '';
      const f = this.form;
      const body = {
        parentId: f.parentId, label: f.label, placement: f.placement, isVisible: f.isVisible, kind: f.kind,
        url: f.kind === 'Url' ? f.url : null,
        siteDocumentId: f.kind === 'Document' ? f.siteDocumentId : null,
        articleId: f.kind === 'Article' ? f.articleId : null,
        content: f.kind === 'Page' ? f.content : null,
        showOnHomePage: f.kind === 'Page' && f.showOnHomePage,
        membersOnly: f.membersOnly
      };
      try {
        if (f.id) await api(`/site-menu/${f.id}`, { method: 'PUT', body });
        else await api('/site-menu', { method: 'POST', body });
        toast('Menu saved');
        this.editing = false;
        await this.refresh();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    async remove() {
      if (!confirm(`Delete "${this.form.label}"?`)) return;
      this.busy = true; this.error = '';
      try {
        await api(`/site-menu/${this.form.id}`, { method: 'DELETE' });
        toast('Menu item deleted');
        this.editing = false;
        await this.refresh();
      } catch (e) { this.error = describeError(e); }
      finally { this.busy = false; }
    },
    async move(item, up) {
      this.error = '';
      try { await api(`/site-menu/${item.id}/move`, { method: 'POST', body: { up } }); await this.refresh(); }
      catch (e) { this.error = describeError(e); }
    },

    // ---- Documents
    pickFile(event) { this.uploadFile = event.target.files[0] ?? null; },
    async uploadDoc() {
      if (!this.uploadFile) { this.uploadError = 'Choose a file to upload.'; return; }
      this.busy = true; this.uploadError = '';
      const data = new FormData();
      data.append('file', this.uploadFile);
      data.append('title', this.uploadTitle);
      try {
        await upload('/site-documents', data);
        toast('Document uploaded');
        this.uploadTitle = ''; this.uploadFile = null; this.uploadKey++;   // a new key gives a fresh, empty file input
        this.docs = await api('/site-documents');
      } catch (e) { this.uploadError = describeError(e); }
      finally { this.busy = false; }
    },
    async deleteDoc(d) {
      if (!confirm(`Delete the document "${d.title}"? Anyone with its link will no longer be able to open it.`)) return;
      this.uploadError = '';
      try { await api(`/site-documents/${d.id}`, { method: 'DELETE' }); toast('Document deleted'); this.docs = await api('/site-documents'); }
      catch (e) { this.uploadError = describeError(e); }
    },
    async copyLink(d) {
      try { await navigator.clipboard.writeText(location.origin + d.url); toast('Link copied'); }
      catch { toast('Could not copy. Right-click Open and copy the link instead.', 'error'); }
    }
}));
