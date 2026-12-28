// Google Material Symbols Sharp (chiseled, sharp 90deg corners — matches SS14 & TGUI aesthetic)
// Any valid Material Symbols Sharp ligature name is accepted; curated aliases provided for ergonomic DX.

export type SwkIconName =
  | 'power_settings_new'
  | 'bolt'
  | 'shield'
  | 'warning'
  | 'check'
  | 'check_circle'
  | 'close'
  | 'add'
  | 'remove'
  | 'refresh'
  | 'settings'
  | 'search'
  | 'terminal'
  | 'lock'
  | 'lock_open'
  | 'arrow_forward'
  | 'arrow_back'
  | 'arrow_upward'
  | 'arrow_downward'
  | 'chevron_right'
  | 'chevron_left'
  | 'expand_more'
  | 'expand_less'
  | 'download'
  | 'upload'
  | 'delete'
  | 'content_copy'
  | 'play_arrow'
  | 'pause'
  | 'sensors'
  | 'build'
  | 'layers'
  | 'light_mode'
  | 'dark_mode'
  | 'desktop_windows'
  | 'code'
  | 'visibility'
  | 'open_in_new'
  | 'menu'
  | 'info'
  | 'error'
  | 'notifications'
  | 'tune'
  | 'filter_list'
  | 'drag_indicator'
  | 'home'
  | 'folder'
  | 'description'
  | 'person'
  | 'chat'
  | 'star'
  | 'bookmark'
  | 'timer'
  | 'grid_view'
  | 'view_list'
  | 'fullscreen'
  | 'volume_up'
  | 'volume_off'
  | 'videocam'
  | 'print'
  | 'image'
  | 'movie'
  | 'radar'
  | 'hub'
  | 'memory'
  | 'science'
  | 'security'
  | 'rocket_launch'
  | (string & {});

// Ergonomic alias map so legacy short names also map cleanly to Material Symbols Sharp ligatures
const ICON_ALIASES: Record<string, string> = {
  power: 'power_settings_new',
  alert: 'warning',
  x: 'close',
  plus: 'add',
  minus: 'remove',
  unlock: 'lock_open',
  'arrow-right': 'arrow_forward',
  'arrow-left': 'arrow_back',
  trash: 'delete',
  copy: 'content_copy',
  play: 'play_arrow',
  radio: 'sensors',
  wrench: 'build',
  sun: 'light_mode',
  moon: 'dark_mode',
  monitor: 'desktop_windows',
  eye: 'visibility',
  'chevron-right': 'chevron_right',
  'external-link': 'open_in_new',
};

export function resolveMaterialSymbol(name: string): string {
  return ICON_ALIASES[name] ?? name;
}

export const FEATURED_MATERIAL_ICONS: readonly string[] = [
  'power_settings_new',
  'bolt',
  'shield',
  'warning',
  'settings',
  'terminal',
  'lock',
  'lock_open',
  'refresh',
  'delete',
  'arrow_forward',
  'arrow_back',
  'add',
  'remove',
  'check',
  'close',
  'search',
  'content_copy',
  'download',
  'upload',
  'sensors',
  'build',
  'layers',
  'tune',
  'info',
  'error',
  'check_circle',
  'notifications',
  'filter_list',
  'drag_indicator',
  'timer',
  'radar',
  'memory',
  'science',
  'security',
  'rocket_launch',
];
