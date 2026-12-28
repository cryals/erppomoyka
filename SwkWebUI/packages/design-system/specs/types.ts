// SPACE-WEB-KIT — Layer C: Platform-Agnostic Component Specification Schema
// Designed as a single source of truth for both Browser Reference UI and future S&box Razor Panels.

export type ComponentStatus = 'review' | 'stable' | 'planned';

export type ComponentCategoryId =
  | 'actions'
  | 'layout'
  | 'navigation'
  | 'data-display'
  | 'forms'
  | 'feedback'
  | 'overlays'
  | 'media'
  | 'utilities';

export interface CatalogItem {
  id: string;
  name: string;
  category: ComponentCategoryId;
  status: ComponentStatus;
  uikitUrl: string;
  summary: string;
  summaryEn: string;
}

export interface PropSpec {
  name: string;
  type: string;
  defaultValue: string;
  required?: boolean;
  description: string;
  sboxParamType?: string;
}

export interface EventSpec {
  name: string;
  payload: string;
  description: string;
  sboxCallback?: string;
}

export interface StateSpec {
  name: string;
  trigger: string;
  cssHook: string;
  description: string;
}

export interface VariantSpec {
  name: string;
  intent: string;
  description: string;
}

export interface SizeSpec {
  name: string;
  height: string;
  paddingX: string;
  fontSize: string;
  iconSize: string;
  description: string;
}

export interface TokenUsageSpec {
  token: string;
  purpose: string;
}

export interface SboxPortingSpec {
  razorClassName: string;
  basePanel: string;
  stylesheetFile: string;
  layoutNotes: string[];
  stylingNotes: string[];
  compatibilityNotes: string[];
  pseudocodeRazor: string;
}

export interface ComponentSpec {
  id: string;
  name: string;
  category: ComponentCategoryId;
  status: ComponentStatus;
  purpose: string;
  uikitReference: string;
  references: {
    tgui: string;
    ss14: string;
    uikit: string;
  };
  properties: PropSpec[];
  events: EventSpec[];
  states: StateSpec[];
  variants: VariantSpec[];
  sizes: SizeSpec[];
  layoutRules: string[];
  tokens: TokenUsageSpec[];
  usageExamples: {
    title: string;
    code: string;
  }[];
  sbox: SboxPortingSpec;
}
