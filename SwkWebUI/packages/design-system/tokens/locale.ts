export type SwkLocale = 'ru' | 'en';

export interface SwkLocalizedText {
  ru: string;
  en: string;
}

export function pickLocaleText(
  text: string | SwkLocalizedText,
  locale: SwkLocale
): string {
  return typeof text === 'string' ? text : text[locale];
}
