// The rows of a list whose edit form (or detail) opens in view, just below the item it is for, rather than below the whole
// list (the Boats screen started this). Each row is { key, item } or, for the form, { key: 'form', form: true }.
//
//   formRows(items, t => t.boatTypeId, editing ? form.boatTypeId : undefined)
//
// openId: the id of the item being edited; null for a new item; undefined when nothing is open.
// A new item's form goes at the top, or at the end with { newAt: 'end' }, or below another item with { after: id }
// (a sub-item below its parent). If the item is not in the list (filtered out, say), the form goes at the top.
export function formRows(items, idOf, openId, { newAt = 'start', after } = {}) {
  const rows = items.map(item => ({ key: 'item-' + idOf(item), item }));
  if (openId === undefined) return rows;
  const form = { key: 'form', form: true };
  const target = openId ?? after;
  const at = target == null ? -1 : rows.findIndex(r => idOf(r.item) === target);
  if (at >= 0) rows.splice(at + 1, 0, form);
  else if (openId == null && newAt === 'end') rows.push(form);
  else rows.unshift(form);
  return rows;
}
