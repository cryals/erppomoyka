import {
  useEffect,
  useLayoutEffect,
  useRef,
  useState,
  type CSSProperties,
  type RefObject,
} from 'react';
import {
  getMotionExitMs,
  type SwkMotionScheme,
  type SwkMotionSpeed,
} from '@swk/design-system';

export type SwkPresenceState = 'entering' | 'entered' | 'exiting' | 'unmounted';

/**
 * Reads the active SPACE-WEB-KIT motion profile from document root (`data-swk-motion`),
 * respecting OS `prefers-reduced-motion` when no explicit profile is set.
 */
export function getActiveMotionScheme(): SwkMotionScheme {
  if (typeof document === 'undefined') return 'expressive';
  const attr = document.documentElement.getAttribute('data-swk-motion');
  if (attr === 'expressive' || attr === 'standard' || attr === 'reduced' || attr === 'off') {
    return attr;
  }
  if (
    typeof window !== 'undefined' &&
    window.matchMedia &&
    window.matchMedia('(prefers-reduced-motion: reduce)').matches
  ) {
    return 'reduced';
  }
  return 'expressive';
}

/**
 * Interruptible enter/exit presence hook for Web React components.
 * Mirrors S&box Razor Panels `:intro` and `:outro` lifecycle 1:1:
 * - Immediately mounts on open (cancels any active exit).
 * - Keeps mounted during crisp M3E exit duration (0ms in `off` profile).
 * - Non-blocking: exiting elements receive `.swk-is-exiting` (`pointer-events: none`).
 */
export function usePresence(
  open: boolean,
  speed: SwkMotionSpeed = 'default'
): { mounted: boolean; state: SwkPresenceState; isExiting: boolean } {
  const [state, setState] = useState<SwkPresenceState>(open ? 'entered' : 'unmounted');
  const timerRef = useRef<number | null>(null);

  useEffect(() => {
    if (timerRef.current !== null) {
      window.clearTimeout(timerRef.current);
      timerRef.current = null;
    }

    if (open) {
      setState((prev) => (prev === 'entered' ? 'entered' : 'entering'));
      return;
    }

    setState((prev) => {
      if (prev === 'unmounted') return 'unmounted';
      const exitMs = getMotionExitMs(speed, getActiveMotionScheme());
      if (exitMs <= 0) return 'unmounted';
      timerRef.current = window.setTimeout(() => {
        setState('unmounted');
        timerRef.current = null;
      }, exitMs);
      return 'exiting';
    });

    return () => {
      if (timerRef.current !== null) {
        window.clearTimeout(timerRef.current);
        timerRef.current = null;
      }
    };
  }, [open, speed]);

  return {
    mounted: state !== 'unmounted',
    state,
    isExiting: state === 'exiting',
  };
}

/**
 * Yoga Flexbox-compatible smooth collapsible disclosure hook (NO CSS Grid `grid-template-rows`).
 * Works identically on Web and maps 1:1 to S&box Panel `height` + `overflow: hidden` transitions.
 */
export function useCollapsible(open: boolean): {
  mounted: boolean;
  isOpen: boolean;
  isExiting: boolean;
  containerRef: RefObject<HTMLDivElement | null>;
  style: CSSProperties;
} {
  const [mounted, setMounted] = useState(open);
  const [isExiting, setIsExiting] = useState(false);
  const [height, setHeight] = useState<string>(open ? 'auto' : '0px');
  const containerRef = useRef<HTMLDivElement>(null);
  const timerRef = useRef<number | null>(null);
  const rafRef = useRef<number | null>(null);
  const firstRender = useRef(true);

  const clearScheduled = () => {
    if (timerRef.current !== null) {
      window.clearTimeout(timerRef.current);
      timerRef.current = null;
    }
    if (rafRef.current !== null) {
      window.cancelAnimationFrame(rafRef.current);
      rafRef.current = null;
    }
  };

  useEffect(() => () => clearScheduled(), []);

  useLayoutEffect(() => {
    if (firstRender.current) {
      firstRender.current = false;
      return;
    }

    clearScheduled();
    const scheme = getActiveMotionScheme();

    if (open) {
      setMounted(true);
      setIsExiting(false);
      if (scheme === 'off') {
        setHeight('auto');
        return;
      }
      // Start from current height (or 0px if freshly mounted) and animate to scrollHeight
      setHeight((prev) => (prev === 'auto' ? 'auto' : prev));
      rafRef.current = window.requestAnimationFrame(() => {
        const el = containerRef.current;
        if (!el) return;
        const target = el.scrollHeight;
        setHeight(`${target}px`);
        const settleMs = scheme === 'reduced' ? 180 : 520;
        timerRef.current = window.setTimeout(() => {
          setHeight('auto');
          timerRef.current = null;
        }, settleMs);
      });
    } else {
      if (!mounted) return;
      const exitMs = getMotionExitMs('default', scheme);
      if (exitMs <= 0) {
        setHeight('0px');
        setIsExiting(false);
        setMounted(false);
        return;
      }
      const el = containerRef.current;
      const currentH = el ? el.scrollHeight : 0;
      setIsExiting(true);
      setHeight(`${currentH}px`);
      rafRef.current = window.requestAnimationFrame(() => {
        // Force layout read before transitioning to 0px
        void containerRef.current?.offsetHeight;
        setHeight('0px');
        timerRef.current = window.setTimeout(() => {
          setMounted(false);
          setIsExiting(false);
          timerRef.current = null;
        }, exitMs);
      });
    }
  }, [open]);

  const style: CSSProperties = {
    height,
    overflow: height === 'auto' && open && !isExiting ? 'visible' : 'hidden',
  };

  return {
    mounted,
    isOpen: open && !isExiting,
    isExiting,
    containerRef,
    style,
  };
}

export interface SlidingIndicatorResult {
  style: CSSProperties;
  ready: boolean;
  animated: boolean;
}

/**
 * Measures the active element inside a Flexbox container to drive a single M3E spring-animated
 * floating indicator (Tab underline/pill, Subnav pill, segmented control).
 * Maps 1:1 to a positioned sibling Panel in S&box Razor Panels.
 */
export function useSlidingIndicator(
  containerRef: RefObject<HTMLElement | null>,
  activeKey: string | number | undefined,
  activeSelector = '.is-active',
  deps: readonly unknown[] = []
): SlidingIndicatorResult {
  const [rect, setRect] = useState<{ x: number; y: number; w: number; h: number } | null>(null);
  const hasMeasuredRef = useRef(false);
  const [animated, setAnimated] = useState(false);

  useLayoutEffect(() => {
    const container = containerRef.current;
    if (!container) return;

    const measure = () => {
      const target = container.querySelector<HTMLElement>(activeSelector);
      if (!target) {
        setRect(null);
        return;
      }
      const next = {
        x: target.offsetLeft,
        y: target.offsetTop,
        w: target.offsetWidth,
        h: target.offsetHeight,
      };
      setRect((prev) => {
        if (prev && prev.x === next.x && prev.y === next.y && prev.w === next.w && prev.h === next.h) {
          return prev;
        }
        return next;
      });
      if (hasMeasuredRef.current) {
        setAnimated(true);
      } else {
        hasMeasuredRef.current = true;
      }
    };

    measure();

    let alive = true;
    const fonts = typeof document !== 'undefined' ? (document as Document & { fonts?: FontFaceSet }).fonts : undefined;
    if (fonts?.ready) {
      fonts.ready.then(() => {
        if (alive) measure();
      });
    }

    if (typeof ResizeObserver !== 'undefined') {
      const ro = new ResizeObserver(measure);
      ro.observe(container);
      return () => {
        alive = false;
        ro.disconnect();
      };
    }

    return () => {
      alive = false;
    };
  }, [containerRef, activeKey, activeSelector, ...deps]);

  const style: CSSProperties = rect
    ? {
        transform: `translate3d(${rect.x}px, ${rect.y}px, 0)`,
        width: `${rect.w}px`,
        height: `${rect.h}px`,
        opacity: 1,
      }
    : { opacity: 0 };

  return {
    style,
    ready: rect !== null,
    animated,
  };
}

/**
 * Tracks navigation direction ('forward' | 'backward') between indexed views
 * (Tab panels, Switcher, Slider, Slideshow, Lightbox) so spatial motion follows user intent.
 */
export function useNavigationDirection(index: number): {
  direction: 'forward' | 'backward' | 'none';
  stepKey: number;
} {
  const prevRef = useRef(index);
  const dirRef = useRef<'forward' | 'backward' | 'none'>('none');
  const stepRef = useRef(0);

  if (prevRef.current !== index) {
    dirRef.current = index > prevRef.current ? 'forward' : 'backward';
    stepRef.current += 1;
    prevRef.current = index;
  }

  return {
    direction: dirRef.current,
    stepKey: stepRef.current,
  };
}

/**
 * Generates CSS custom property `--swk-stagger-i` for bounded M3E item cascade.
 * Capped at `maxIndex` (default 8) so long lists complete promptly without sluggish lag.
 */
export function getStaggerStyle(index: number, maxIndex = 8): CSSProperties {
  return {
    ['--swk-stagger-i' as string]: Math.max(0, Math.min(index, maxIndex)),
  };
}
