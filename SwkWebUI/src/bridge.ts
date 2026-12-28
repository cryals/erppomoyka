export type SwkTheme = 'nanotrasen' | 'ss14-system';
export type SwkColorMode = 'dark' | 'light';
export type SwkShape = 'nano' | 'tgui';
export type SwkMotion = 'expressive' | 'standard' | 'reduced' | 'off';
export type SwkLang = 'ru' | 'en';

export interface SwkPreferences {
  theme: SwkTheme;
  mode: SwkColorMode;
  shape: SwkShape;
  motion: SwkMotion;
  speed: number;
  lang: SwkLang;
}

export interface SwkBridgeEnvelope<T = unknown> {
  type: 'prefs' | 'state' | 'sprite' | 'proto_sprite';
  view?: string;
  title?: string;
  prefs?: Partial<SwkPreferences>;
  data?: T;
  key?: string;
  id?: string;
  v?: number;
}

export const DEFAULT_PREFS: SwkPreferences = {
  theme: 'nanotrasen',
  mode: 'dark',
  shape: 'nano',
  motion: 'expressive',
  speed: 1.0,
  lang: 'ru',
};

const BASE_DURATIONS: Record<Exclude<SwkMotion, 'off'>, Record<string, number>> = {
  expressive: {
    '--swk-motion-spatial-fast-duration': 125,
    '--swk-motion-spatial-default-duration': 190,
    '--swk-motion-spatial-slow-duration': 260,
    '--swk-motion-effects-fast-duration': 65,
    '--swk-motion-effects-default-duration': 95,
    '--swk-motion-effects-slow-duration': 140,
    '--swk-motion-exit-fast-duration': 70,
    '--swk-motion-exit-default-duration': 100,
    '--swk-motion-exit-slow-duration': 130,
    '--swk-motion-stagger-step': 10,
  },
  standard: {
    '--swk-motion-spatial-fast-duration': 110,
    '--swk-motion-spatial-default-duration': 170,
    '--swk-motion-spatial-slow-duration': 240,
    '--swk-motion-effects-fast-duration': 60,
    '--swk-motion-effects-default-duration': 90,
    '--swk-motion-effects-slow-duration': 130,
    '--swk-motion-exit-fast-duration': 65,
    '--swk-motion-exit-default-duration': 90,
    '--swk-motion-exit-slow-duration': 120,
    '--swk-motion-stagger-step': 8,
  },
  reduced: {
    '--swk-motion-spatial-fast-duration': 75,
    '--swk-motion-spatial-default-duration': 95,
    '--swk-motion-spatial-slow-duration': 120,
    '--swk-motion-effects-fast-duration': 60,
    '--swk-motion-effects-default-duration': 80,
    '--swk-motion-effects-slow-duration': 105,
    '--swk-motion-exit-fast-duration': 60,
    '--swk-motion-exit-default-duration': 80,
    '--swk-motion-exit-slow-duration': 95,
    '--swk-motion-stagger-step': 0,
  },
};

const isEmbeddedHost = () => typeof window !== 'undefined' && window.location.hostname === 'swk.local';

export function applyPreferencesToDom(prefs: SwkPreferences): void {
  const root = document.documentElement;
  root.setAttribute('data-swk-theme', prefs.theme);
  root.setAttribute('data-swk-mode', prefs.mode);
  root.setAttribute('data-swk-shape', prefs.shape);
  root.setAttribute('data-swk-motion', prefs.motion);
  if (isEmbeddedHost()) {
    root.setAttribute('data-swk-embedded', 'true');
  }
  root.lang = prefs.lang;

  const speed = Number.isFinite(prefs.speed) ? Math.min(2.0, Math.max(0.5, prefs.speed)) : 1.0;

  if (prefs.motion === 'off') {
    for (const key of Object.keys(BASE_DURATIONS.expressive)) {
      root.style.setProperty(key, '0ms');
    }
    return;
  }

  const base = BASE_DURATIONS[prefs.motion] ?? BASE_DURATIONS.expressive;
  for (const [key, ms] of Object.entries(base)) {
    const scaled = ms <= 0 ? 0 : Math.max(16, Math.round(ms / speed));
    root.style.setProperty(key, `${scaled}ms`);
  }
}

function encodeBase64Url(text: string): string {
  const bytes = new TextEncoder().encode(text);
  let binary = '';
  for (let i = 0; i < bytes.length; i++) {
    binary += String.fromCharCode(bytes[i]);
  }
  return btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/g, '');
}

export function sendAction(action: string, payload?: Record<string, unknown>): void {
  if (!isEmbeddedHost()) {
    return;
  }

  const encoded = payload ? encodeBase64Url(JSON.stringify(payload)) : '';
  const url = encoded
    ? `http://swk.local/__swk__/msg?action=${encodeURIComponent(action)}&data=${encodeURIComponent(encoded)}`
    : `http://swk.local/__swk__/msg?action=${encodeURIComponent(action)}`;

  fetch(url, { method: 'GET', cache: 'no-store', priority: 'high' } as RequestInit).catch(() => {
    // Ignore transient cancellation when window closes mid-action
  });
}

export function entitySpriteUrl(key: string, version: number): string {
  return `http://swk.local/__swk__/sprite?key=${encodeURIComponent(key)}&v=${version}`;
}

export function protoSpriteUrl(protoId: string, version: number): string {
  return `http://swk.local/__swk__/proto?id=${encodeURIComponent(protoId)}&v=${version}`;
}

export function assetUrl(resPath: string): string {
  return `http://swk.local/__swk__/asset?path=${encodeURIComponent(resPath)}`;
}

export function getInitialViewFromQuery(): string {
  const params = new URLSearchParams(window.location.search);
  return params.get('view') || 'unknown';
}

export function registerBridgeReceiver(onEnvelope: (envelope: SwkBridgeEnvelope) => void): () => void {
  const w = window as unknown as {
    __swkReceive?: (raw: string) => void;
    __swkRequestPaintAck?: (generation: number) => void;
  };

  w.__swkReceive = (raw: string) => {
    try {
      const parsed = JSON.parse(raw) as SwkBridgeEnvelope;
      onEnvelope(parsed);
    } catch {
      // Ignore malformed payloads
    }
  };

  w.__swkRequestPaintAck = (generation) => {
    requestAnimationFrame(() => {
      requestAnimationFrame(() => {
        sendAction('__painted', { generation });
      });
    });
  };

  sendAction('__ready');

  return () => {
    delete w.__swkReceive;
    delete w.__swkRequestPaintAck;
  };
}
