/** ADR-098: the flag of a country by its two-letter code, from flag-icons 7.10.0 (MIT, flags/LICENSE), kept with the portal and in the app. */
const files = import.meta.glob<string>('./flags/*.png', { eager: true, query: '?url&no-inline', import: 'default' });

export const flagOf = (alpha2: string | null | undefined): string | null => (alpha2 && files[`./flags/${alpha2.toLowerCase()}.png`]) || null;
