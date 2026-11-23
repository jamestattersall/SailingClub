// Vue Router's browser build imports the optional Vue devtools helper. The app does not need it, so this stub stands in
// (no extra download, works offline). Browser-extension devtools still work for Vue itself; only router timeline events are lost.
export function setupDevtoolsPlugin() {}
export const isPerformanceSupported = () => false;
export const now = () => Date.now();
export const getDevtoolsGlobalHook = () => undefined;
export const getTarget = () => globalThis;
export const isProxyAvailable = typeof Proxy === 'function';
export const HOOK_SETUP = 'devtools-plugin:setup';
export const HOOK_PLUGIN_SETTINGS_SET = 'plugin:settings:set';
