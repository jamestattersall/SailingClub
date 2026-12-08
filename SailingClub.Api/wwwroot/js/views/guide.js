import { defineView } from '../defineView.js';
import { renderText } from '../markup.js';

// The User guide (#/guide): help for the club office, searchable. The text lives in data/office-guide.txt, in the site's
// simple formatting, so it can be updated without touching code:
//
//   # Chapter title
//   Who: Admin, Treasurer          (optional, straight after the chapter; "Everyone" or a list of roles)
//
//   ## Topic title
//   The topic's text: paragraphs, - lists, **bold**, [links](#/members) ...
//
// Typing in the search box shows only the topics containing every word typed (in the chapter, the topic's title or its
// text), opened, with the words highlighted.

const ROLES = ['Admin', 'Secretary', 'Treasurer'];

function parse(text) {
  const chapters = [];
  let chapter = null, topic = null;
  const finish = () => { if (topic) { topic.body = topic.lines.join('\n').trim(); delete topic.lines; } topic = null; };
  for (const line of text.replace(/\r\n?/g, '\n').split('\n')) {
    const h1 = line.match(/^#\s+(.+)$/), h2 = line.match(/^##\s+(.+)$/);
    if (h1) { finish(); chapter = { title: h1[1].trim(), who: [], topics: [] }; chapters.push(chapter); }
    else if (h2 && chapter) { finish(); topic = { title: h2[1].trim(), lines: [] }; chapter.topics.push(topic); }
    else if (chapter && !topic && /^Who:/i.test(line)) {
      const who = line.slice(4).trim();
      chapter.who = /^everyone$/i.test(who) ? [] : ROLES.filter(r => new RegExp(`\\b${r}\\b`, 'i').test(who));
    }
    else if (topic) topic.lines.push(line);
  }
  finish();
  chapters.forEach((c, n) => {
    c.key = 'c' + n;
    c.topics.forEach((t, m) => {
      t.key = `c${n}t${m}`;
      t.html = renderText(t.body);
      // What the search looks through: the words people read, without the formatting marks or link addresses.
      t.search = `${c.title} ${t.title} ${t.body.replace(/\]\([^)]*\)/g, ']')}`.toLowerCase().replace(/[*_#\[\]]/g, '');
    });
  });
  return chapters;
}

const escapeRegex = s => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
const escapeHtml = s => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

// Wraps each search word in <mark>, in text only: never inside a tag or an HTML entity such as &amp;.
function highlight(html, words) {
  if (!words.length) return html;
  const re = new RegExp(`(?<!&[a-z#0-9]*)(${words.map(escapeRegex).join('|')})`, 'gi');
  return html.replace(/(^|>)([^<]+)/g, (m, open, text) => open + text.replace(re, '<mark>$1</mark>'));
}

export const GuideView = defineView('#guide-tpl', () => ({
    chapters: [], error: '', query: '', mineOnly: true,

    async load() {
      try {
        const res = await fetch('/data/office-guide.txt', { credentials: 'same-origin' });
        if (!res.ok) throw new Error();
        this.chapters = parse(await res.text());
      } catch { this.error = 'The guide could not be loaded. Refresh the page to try again.'; }
    },

    // The words typed, ignoring very short ones and punctuation.
    words() { return this.query.toLowerCase().split(/[^a-z0-9£'’-]+/i).filter(w => w.length > 1); },
    // An Admin sees everything; others see "Everyone" chapters and the ones for their roles, unless they untick the box.
    forMe(c) {
      if (!this.mineOnly || !c.who.length) return true;
      return c.who.some(r => this.can(r)) || this.can('Admin');
    },
    // The chapters to show, each with the topics that match the search.
    shown(all = false) {
      const words = this.words();
      return this.chapters.filter(c => all || this.forMe(c))
        .map(c => ({ ...c, topics: c.topics.filter(t => words.every(w => t.search.includes(w))) }))
        .filter(c => c.topics.length);
    },
    count(all = false) { return this.shown(all).reduce((n, c) => n + c.topics.length, 0); },
    // Matches in chapters for other roles, hidden by "Only show parts for my role".
    hiddenCount() { return this.searching() && this.mineOnly ? this.count(true) - this.count() : 0; },
    searching() { return this.words().length > 0; },
    title(t) { return highlight(escapeHtml(t.title), this.words()); },
    body(t) { return highlight(t.html, this.words()); },
    whoText(c) { return c.who.length ? 'For ' + c.who.join(', ').replace(/, ([^,]*)$/, ' and $1') : 'For everyone'; },

    clear() { this.query = ''; document.getElementById('guide-search')?.focus(); },
    goTo(c) { document.getElementById('guide-' + c.key)?.scrollIntoView({ behavior: 'smooth', block: 'start' }); },
    openAll(open) { document.querySelectorAll('.guide details').forEach(d => { d.open = open; }); }
}));
