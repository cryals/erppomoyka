// SPACE-WEB-KIT — Layer A: Material Design 3 Expressive Motion Physics System
// Official M3 Expressive & Standard spring tokens + Web & S&box cubic-bezier conversions.
// Spec reference: https://m3.material.io/styles/motion/overview/specs
//
// Core M3 Expressive rule (1:1 Web & S&box Razor Panels parity):
// - Spatial springs (damping 0.6–0.8, overshoot allowed): position, scale, size, rotation, flex-grow, corners.
// - Effects springs (damping 1.0, ZERO overshoot): opacity, color, background-color, border-color, shadow.
// - Asymmetric exits: faster than enter (130–240ms) with critical damping (ζ = 1.0, zero overshoot).

import type { SwkLocale } from './locale';

export type SwkMotionScheme = 'expressive' | 'standard' | 'reduced' | 'off';
export type SwkMotionKind = 'spatial' | 'effects';
export type SwkMotionSpeed = 'fast' | 'default' | 'slow';

export interface SwkMotionSchemeMeta {
  id: SwkMotionScheme;
  label: string;
  shortLabel: string;
  description: string;
  descriptionEn: string;
}

export const SWK_MOTION_SCHEMES: readonly SwkMotionSchemeMeta[] = [
  {
    id: 'expressive',
    label: 'M3 Expressive',
    shortLabel: 'Expressive',
    description: 'Полноценная пружинная физика M3E (ζ = 0.6-0.8), морфинг углов/фасок, связанная реакция групп и каскады пунктов.',
    descriptionEn: 'Full M3E spring physics (ζ = 0.6-0.8), corner/chamfer morphing, connected group neighbor physics, and staggered cascades.',
  },
  {
    id: 'standard',
    label: 'M3 Standard',
    shortLabel: 'Standard',
    description: 'Сдержанная физика M3 Standard (ζ = 0.9) с минимальным overshoot и короткими переходами.',
    descriptionEn: 'Restrained M3 Standard spring physics (ζ = 0.9) with subtle overshoot and compact transitions.',
  },
  {
    id: 'reduced',
    label: 'Reduced Motion',
    shortLabel: 'Reduced',
    description: 'Без перемещения, overshoot, масштаба и каскадов - только мягкие fade и переходы цвета (ζ = 1.0).',
    descriptionEn: 'Zero spatial travel, overshoot, scaling, or cascades - gentle opacity and color fades only (ζ = 1.0).',
  },
  {
    id: 'off',
    label: 'Off',
    shortLabel: 'Off',
    description: 'Мгновенное переключение состояний (0ms) без переходов и задержек размонтирования.',
    descriptionEn: 'Instant state transitions (0ms) with zero animation duration or unmount delay.',
  },
] as const;

export function getMotionSchemeDescription(meta: SwkMotionSchemeMeta, locale: SwkLocale): string {
  return locale === 'en' ? meta.descriptionEn : meta.description;
}

export interface SwkMotionTokenSpec {
  id: `${SwkMotionKind}-${SwkMotionSpeed}`;
  label: string;
  kind: SwkMotionKind;
  speed: SwkMotionSpeed;
  damping: number;
  stiffness: number;
  curve: string;
  durationMs: number;
  cssCurveVar: string;
  cssDurationVar: string;
  usage: string;
  usageEn?: string;
}

export const SWK_MOTION_EXPRESSIVE: readonly SwkMotionTokenSpec[] = [
  {
    id: 'spatial-fast',
    label: 'Expressive Fast Spatial',
    kind: 'spatial',
    speed: 'fast',
    damping: 0.6,
    stiffness: 800,
    curve: 'cubic-bezier(0.42, 1.67, 0.21, 0.90)',
    durationMs: 350,
    cssCurveVar: '--swk-motion-spatial-fast-curve',
    cssDurationVar: '--swk-motion-spatial-fast-duration',
    usage: 'Кнопки, морфинг фасок/углов, ButtonGroup, чекбоксы, радио, иконки, стрелки, тултипы.',
    usageEn: 'Buttons, chamfer/corner morphing, ButtonGroup, checkboxes, radios, icons, arrows, tooltips.',
  },
  {
    id: 'spatial-default',
    label: 'Expressive Default Spatial',
    kind: 'spatial',
    speed: 'default',
    damping: 0.8,
    stiffness: 380,
    curve: 'cubic-bezier(0.38, 1.21, 0.22, 1.00)',
    durationMs: 500,
    cssCurveVar: '--swk-motion-spatial-default-curve',
    cssDurationVar: '--swk-motion-spatial-default-duration',
    usage: 'Dropdown, Dropnav, Dropbar, Select, Modal, Accordion, индикатор Tab, Notification, Progress.',
    usageEn: 'Dropdown, Dropnav, Dropbar, Select, Modal, Accordion, Tab indicator, Notification, Progress.',
  },
  {
    id: 'spatial-slow',
    label: 'Expressive Slow Spatial',
    kind: 'spatial',
    speed: 'slow',
    damping: 0.8,
    stiffness: 200,
    curve: 'cubic-bezier(0.39, 1.29, 0.35, 0.98)',
    durationMs: 650,
    cssCurveVar: '--swk-motion-spatial-slow-curve',
    cssDurationVar: '--swk-motion-spatial-slow-duration',
    usage: 'Крупные переходы: Off-canvas панели, Lightbox, полноэкранные модалки, Slider и Slideshow.',
    usageEn: 'Large transitions: Off-canvas drawers, Lightbox, full-screen modals, Slider, and Slideshow.',
  },
  {
    id: 'effects-fast',
    label: 'Expressive Fast Effects',
    kind: 'effects',
    speed: 'fast',
    damping: 1,
    stiffness: 3800,
    curve: 'cubic-bezier(0.31, 0.94, 0.34, 1.00)',
    durationMs: 150,
    cssCurveVar: '--swk-motion-effects-fast-curve',
    cssDurationVar: '--swk-motion-effects-fast-duration',
    usage: 'Цвет, фон, тонкая 1px обводка, hover/focus-подсветка и быстрый fade (без overshoot).',
    usageEn: 'Color, background, 1px outline, hover/focus highlight, and crisp fade (zero overshoot).',
  },
  {
    id: 'effects-default',
    label: 'Expressive Default Effects',
    kind: 'effects',
    speed: 'default',
    damping: 1,
    stiffness: 1600,
    curve: 'cubic-bezier(0.34, 0.80, 0.34, 1.00)',
    durationMs: 200,
    cssCurveVar: '--swk-motion-effects-default-curve',
    cssDurationVar: '--swk-motion-effects-default-duration',
    usage: 'Прозрачность меню, подложек, оверлеев и карточек (критическое демпфирование ζ = 1).',
    usageEn: 'Opacity of menus, backdrops, overlays, and cards (critically damped ζ = 1).',
  },
  {
    id: 'effects-slow',
    label: 'Expressive Slow Effects',
    kind: 'effects',
    speed: 'slow',
    damping: 1,
    stiffness: 800,
    curve: 'cubic-bezier(0.34, 0.88, 0.34, 1.00)',
    durationMs: 300,
    cssCurveVar: '--swk-motion-effects-slow-curve',
    cssDurationVar: '--swk-motion-effects-slow-duration',
    usage: 'Полноэкранные затемнения backdrop, смена фоновых слоёв и длинный fade.',
    usageEn: 'Full-screen backdrop dimming, theme layer shifts, and extended fades.',
  },
] as const;

export const SWK_MOTION_STANDARD: readonly SwkMotionTokenSpec[] = [
  {
    id: 'spatial-fast',
    label: 'Standard Fast Spatial',
    kind: 'spatial',
    speed: 'fast',
    damping: 0.9,
    stiffness: 1400,
    curve: 'cubic-bezier(0.27, 1.06, 0.18, 1.00)',
    durationMs: 350,
    cssCurveVar: '--swk-motion-spatial-fast-curve',
    cssDurationVar: '--swk-motion-spatial-fast-duration',
    usage: 'Сдержанная пространственная пружина для малых контролов.',
    usageEn: 'Restrained spatial spring for small interactive controls.',
  },
  {
    id: 'spatial-default',
    label: 'Standard Default Spatial',
    kind: 'spatial',
    speed: 'default',
    damping: 0.9,
    stiffness: 700,
    curve: 'cubic-bezier(0.27, 1.06, 0.18, 1.00)',
    durationMs: 500,
    cssCurveVar: '--swk-motion-spatial-default-curve',
    cssDurationVar: '--swk-motion-spatial-default-duration',
    usage: 'Сдержанная пружина для меню, модалок, вкладок и раскрывающихся блоков.',
    usageEn: 'Restrained spring for menus, modals, tabs, and collapsible blocks.',
  },
  {
    id: 'spatial-slow',
    label: 'Standard Slow Spatial',
    kind: 'spatial',
    speed: 'slow',
    damping: 0.9,
    stiffness: 300,
    curve: 'cubic-bezier(0.27, 1.06, 0.18, 1.00)',
    durationMs: 750,
    cssCurveVar: '--swk-motion-spatial-slow-curve',
    cssDurationVar: '--swk-motion-spatial-slow-duration',
    usage: 'Плавные полноэкранные и боковые переходы с минимальным overshoot.',
    usageEn: 'Smooth full-screen and drawer transitions with minimal overshoot.',
  },
  {
    id: 'effects-fast',
    label: 'Standard Fast Effects',
    kind: 'effects',
    speed: 'fast',
    damping: 1,
    stiffness: 3800,
    curve: 'cubic-bezier(0.31, 0.94, 0.34, 1.00)',
    durationMs: 150,
    cssCurveVar: '--swk-motion-effects-fast-curve',
    cssDurationVar: '--swk-motion-effects-fast-duration',
    usage: 'Цвет, фон, границы и быстрый fade (ζ = 1).',
    usageEn: 'Color, background, border, and crisp fade (ζ = 1).',
  },
  {
    id: 'effects-default',
    label: 'Standard Default Effects',
    kind: 'effects',
    speed: 'default',
    damping: 1,
    stiffness: 1600,
    curve: 'cubic-bezier(0.34, 0.80, 0.34, 1.00)',
    durationMs: 200,
    cssCurveVar: '--swk-motion-effects-default-curve',
    cssDurationVar: '--swk-motion-effects-default-duration',
    usage: 'Прозрачность оверлеев и поверхностей (ζ = 1).',
    usageEn: 'Opacity of overlays and surfaces (ζ = 1).',
  },
  {
    id: 'effects-slow',
    label: 'Standard Slow Effects',
    kind: 'effects',
    speed: 'slow',
    damping: 1,
    stiffness: 800,
    curve: 'cubic-bezier(0.34, 0.88, 0.34, 1.00)',
    durationMs: 300,
    cssCurveVar: '--swk-motion-effects-slow-curve',
    cssDurationVar: '--swk-motion-effects-slow-duration',
    usage: 'Длинный fade фонов и backdrop-слоёв (ζ = 1).',
    usageEn: 'Extended fade for backdrops and background layers (ζ = 1).',
  },
] as const;

export const SWK_MOTION_REDUCED: readonly SwkMotionTokenSpec[] = [
  {
    id: 'spatial-fast',
    label: 'Reduced Fast (Fade Only)',
    kind: 'spatial',
    speed: 'fast',
    damping: 1,
    stiffness: 3800,
    curve: 'cubic-bezier(0.31, 0.94, 0.34, 1.00)',
    durationMs: 140,
    cssCurveVar: '--swk-motion-spatial-fast-curve',
    cssDurationVar: '--swk-motion-spatial-fast-duration',
    usage: 'Без пространственного смещения, масштаба и overshoot - только плавный отклик.',
    usageEn: 'No spatial travel, scaling, or overshoot - smooth state feedback only.',
  },
  {
    id: 'spatial-default',
    label: 'Reduced Default (Fade Only)',
    kind: 'spatial',
    speed: 'default',
    damping: 1,
    stiffness: 1600,
    curve: 'cubic-bezier(0.34, 0.80, 0.34, 1.00)',
    durationMs: 160,
    cssCurveVar: '--swk-motion-spatial-default-curve',
    cssDurationVar: '--swk-motion-spatial-default-duration',
    usage: 'Мягкий fade для меню, модалок и вкладок без смещения и каскада.',
    usageEn: 'Gentle fade for menus, modals, and tabs without travel or stagger.',
  },
  {
    id: 'spatial-slow',
    label: 'Reduced Slow (Fade Only)',
    kind: 'spatial',
    speed: 'slow',
    damping: 1,
    stiffness: 800,
    curve: 'cubic-bezier(0.34, 0.88, 0.34, 1.00)',
    durationMs: 200,
    cssCurveVar: '--swk-motion-spatial-slow-curve',
    cssDurationVar: '--swk-motion-spatial-slow-duration',
    usage: 'Спокойный fade крупных панелей без движения по экрану.',
    usageEn: 'Calm fade for large panels without across-screen movement.',
  },
  {
    id: 'effects-fast',
    label: 'Reduced Fast Effects',
    kind: 'effects',
    speed: 'fast',
    damping: 1,
    stiffness: 3800,
    curve: 'cubic-bezier(0.31, 0.94, 0.34, 1.00)',
    durationMs: 120,
    cssCurveVar: '--swk-motion-effects-fast-curve',
    cssDurationVar: '--swk-motion-effects-fast-duration',
    usage: 'Короткий переход цвета, границы и прозрачности (ζ = 1).',
    usageEn: 'Short color, border, and opacity transition (ζ = 1).',
  },
  {
    id: 'effects-default',
    label: 'Reduced Default Effects',
    kind: 'effects',
    speed: 'default',
    damping: 1,
    stiffness: 1600,
    curve: 'cubic-bezier(0.34, 0.80, 0.34, 1.00)',
    durationMs: 150,
    cssCurveVar: '--swk-motion-effects-default-curve',
    cssDurationVar: '--swk-motion-effects-default-duration',
    usage: 'Спокойный fade поверхностей и оверлеев (ζ = 1).',
    usageEn: 'Calm fade for surfaces and overlays (ζ = 1).',
  },
  {
    id: 'effects-slow',
    label: 'Reduced Slow Effects',
    kind: 'effects',
    speed: 'slow',
    damping: 1,
    stiffness: 800,
    curve: 'cubic-bezier(0.34, 0.88, 0.34, 1.00)',
    durationMs: 180,
    cssCurveVar: '--swk-motion-effects-slow-curve',
    cssDurationVar: '--swk-motion-effects-slow-duration',
    usage: 'Спокойный fade backdrop-слоёв (ζ = 1).',
    usageEn: 'Calm fade for backdrop layers (ζ = 1).',
  },
] as const;

export const SWK_MOTION_OFF: readonly SwkMotionTokenSpec[] = SWK_MOTION_REDUCED.map((tok) => ({
  ...tok,
  label: tok.label.replace('Reduced', 'Off').replace(' (Fade Only)', ''),
  durationMs: 0,
  usage: 'Анимации отключены (0ms, мгновенное переключение состояния).',
  usageEn: 'Animations disabled (0ms instant state transitions).',
}));

export function getMotionTokenUsage(tok: SwkMotionTokenSpec, locale: SwkLocale): string {
  return locale === 'en' ? (tok.usageEn ?? tok.usage) : tok.usage;
}

export const SWK_MOTION_EXIT_DURATION_MS: Record<SwkMotionSpeed, number> = {
  fast: 130,
  default: 180,
  slow: 240,
};

export function getMotionTokens(scheme: SwkMotionScheme): readonly SwkMotionTokenSpec[] {
  switch (scheme) {
    case 'standard':
      return SWK_MOTION_STANDARD;
    case 'reduced':
      return SWK_MOTION_REDUCED;
    case 'off':
      return SWK_MOTION_OFF;
    case 'expressive':
    default:
      return SWK_MOTION_EXPRESSIVE;
  }
}

export function getMotionExitMs(speed: SwkMotionSpeed, scheme: SwkMotionScheme = 'expressive'): number {
  if (scheme === 'off') return 0;
  if (scheme === 'reduced') {
    return speed === 'fast' ? 100 : speed === 'slow' ? 140 : 120;
  }
  return SWK_MOTION_EXIT_DURATION_MS[speed];
}

/**
 * Analytical M3 damped harmonic spring evaluator (mass = 1, x(0) = 0 -> target = 1, v(0) = 0).
 * Identical physics math ports directly to S&box C# Panel.Tick().
 */
export function evaluateM3Spring(dampingRatio: number, stiffness: number, timeSeconds: number): number {
  if (timeSeconds <= 0) return 0;
  const omega0 = Math.sqrt(Math.max(1, stiffness));
  const zeta = Math.max(0.05, dampingRatio);

  if (zeta < 1) {
    // Underdamped (M3 Expressive spatial springs -> energetic overshoot)
    const omegaD = omega0 * Math.sqrt(1 - zeta * zeta);
    const decay = Math.exp(-zeta * omega0 * timeSeconds);
    return (
      1 -
      decay *
        (Math.cos(omegaD * timeSeconds) +
          (zeta / Math.sqrt(1 - zeta * zeta)) * Math.sin(omegaD * timeSeconds))
    );
  }
  if (Math.abs(zeta - 1) < 1e-4) {
    // Critically damped (M3 Effects springs -> fastest settle, zero overshoot)
    const decay = Math.exp(-omega0 * timeSeconds);
    return 1 - decay * (1 + omega0 * timeSeconds);
  }
  // Overdamped
  const r1 = -omega0 * (zeta - Math.sqrt(zeta * zeta - 1));
  const r2 = -omega0 * (zeta + Math.sqrt(zeta * zeta - 1));
  const c2 = r1 / (r1 - r2);
  const c1 = 1 - c2;
  return 1 - (c1 * Math.exp(r1 * timeSeconds) + c2 * Math.exp(r2 * timeSeconds));
}

export interface SwkSpringState {
  value: number;
  velocity: number;
}

/**
 * Velocity-preserving incremental M3 spring step (exact semi-implicit / analytical port of
 * UiMotionSpring for interruptible interactive values in both Web and S&box C# Panel.Tick()).
 */
export function advanceM3Spring(
  state: SwkSpringState,
  target: number,
  deltaSeconds: number,
  dampingRatio = 0.6,
  stiffness = 800
): SwkSpringState {
  if (!Number.isFinite(target) || !Number.isFinite(deltaSeconds) || deltaSeconds <= 0) {
    return state;
  }
  const dt = Math.min(deltaSeconds, 0.05);
  const zeta = Math.max(0.05, Math.min(1, dampingRatio));
  const omega0 = Math.sqrt(Math.max(1, stiffness));
  const x0 = state.value - target;
  const v0 = state.velocity;

  let nextX: number;
  let nextV: number;

  if (zeta < 1 - 1e-4) {
    const omegaD = omega0 * Math.sqrt(1 - zeta * zeta);
    const decay = Math.exp(-zeta * omega0 * dt);
    const cos = Math.cos(omegaD * dt);
    const sin = Math.sin(omegaD * dt);
    const c2 = (v0 + zeta * omega0 * x0) / omegaD;
    nextX = decay * (x0 * cos + c2 * sin);
    nextV =
      decay *
      ((-zeta * omega0 * x0 + omegaD * c2) * cos + (-zeta * omega0 * c2 - omegaD * x0) * sin);
  } else {
    const decay = Math.exp(-omega0 * dt);
    const c2 = v0 + omega0 * x0;
    nextX = decay * (x0 + c2 * dt);
    nextV = decay * (c2 - omega0 * (x0 + c2 * dt));
  }

  if (Math.abs(nextX) < 1e-4 && Math.abs(nextV) < 1e-3) {
    return { value: target, velocity: 0 };
  }
  return { value: target + nextX, velocity: nextV };
}
