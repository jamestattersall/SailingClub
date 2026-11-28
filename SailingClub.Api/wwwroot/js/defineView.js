// Turns a view written as a small "factory" (returns state and methods in one object) into a Vue 3 component.
//
//   export const BoatsView = defineView('#boats-tpl', () => ({ items: [], async load() { ... } }));
//   export const MemberEditView = defineView('#member-edit-tpl', id => ({ ... }), ['id']);   // 'id' comes from the route
//
// The template lives in index.html as <template id="...">. If the view has a load() method it runs when the view mounts,
// and an unload() method (to stop timers) runs when it goes.
// Vue Router reuses nothing between pages (the router view is keyed by URL), so each visit starts with fresh state.
export function defineView(templateId, factory, props = []) {
  return {
    template: templateId,
    props,
    data() { return factory(...props.map(p => this[p])); },
    created() {
      // Methods sit in the data object, so bind them once: they can then be passed around (setTimeout, callbacks) safely.
      const data = this.$data;
      for (const key of Object.keys(data)) if (typeof data[key] === 'function') data[key] = data[key].bind(this);
    },
    mounted() { if (typeof this.load === 'function') this.load(); },
    unmounted() { if (typeof this.unload === 'function') this.unload(); }
  };
}
