// Turns page text written by an admin into HTML, safely. All text is escaped first, so typing HTML shows it as text and
// cannot run script; only this small set of formatting becomes markup:
//
//   # Heading            ## Smaller heading      ### Smaller still
//   - item  (or * item)  a bulleted list          1. item   a numbered list
//   **bold**   *italic*   [link text](https://...)   bare https://... addresses become links
//   A blank line starts a new paragraph; a single line break is kept.

const escape = s => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;').replace(/'/g, '&#39;');

// The same kinds of link the server accepts in menus: web, email and phone addresses, and pages of this site.
// ("//x" and "/\x" are other sites to a browser, so a path must not start that way.)
const safeHref = url => /^(https?:\/\/|mailto:|tel:|#\/|\/(?![\/\\]))/i.test(url) ? url : null;
const opensNewTab = url => /^https?:\/\//i.test(url) || url.startsWith('/api/site/documents/');

function link(href, text) {
  const target = opensNewTab(href) ? ' target="_blank" rel="noopener"' : '';
  return `<a href="${href}"${target}>${text}</a>`;
}

// Works on already-escaped text, so the captured pieces are safe to put back into markup.
function inline(s) {
  const links = [];
  const keep = html => `\u0000${links.push(html) - 1}\u0000`;   // park finished links so later rules leave them alone
  s = s.replace(/\[([^\]]+)\]\(([^)\s]+)\)/g, (m, text, url) => {
    const href = safeHref(url.replace(/&amp;/g, '&'));
    return href ? keep(link(escape(href), text)) : m;
  });
  s = s.replace(/https?:\/\/[^\s<]+[^\s<.,;:!?)'"&]/g, url => keep(link(url, url)));
  s = s.replace(/\*\*(.+?)\*\*/g, '<strong>$1</strong>').replace(/(^|[^*])\*([^*\s][^*]*?)\*/g, '$1<em>$2</em>');
  return s.replace(/\u0000(\d+)\u0000/g, (m, n) => links[Number(n)]);
}

export function renderText(text) {
  // NULs are removed because inline() uses them as placeholders.
  const lines = escape(String(text ?? '').replace(/\u0000/g, '').replace(/\r\n?/g, '\n')).split('\n');
  const out = [];
  let para = [], list = null;
  const flushPara = () => { if (para.length) out.push(`<p>${para.map(inline).join('<br>')}</p>`); para = []; };
  const flushList = () => { if (list) out.push(`<${list.tag}>${list.items.map(i => `<li>${inline(i)}</li>`).join('')}</${list.tag}>`); list = null; };

  for (const line of lines) {
    const heading = line.match(/^(#{1,3})\s+(.*)$/);
    const bullet = line.match(/^\s*[-*]\s+(.*)$/);
    const numbered = line.match(/^\s*\d+[.)]\s+(.*)$/);
    if (!line.trim()) { flushPara(); flushList(); }
    else if (heading) { flushPara(); flushList(); const level = heading[1].length + 1; out.push(`<h${level}>${inline(heading[2])}</h${level}>`); }
    else if (bullet || numbered) {
      flushPara();
      const tag = bullet ? 'ul' : 'ol';
      if (list?.tag !== tag) { flushList(); list = { tag, items: [] }; }
      list.items.push((bullet ?? numbered)[1]);
    }
    else { flushList(); para.push(line); }
  }
  flushPara(); flushList();
  return out.join('\n');
}
