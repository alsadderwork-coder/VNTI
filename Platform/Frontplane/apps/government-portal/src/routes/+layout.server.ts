import { country } from '#lib/server/api.js';
import type { LayoutServerLoad } from './$types';

export const load: LayoutServerLoad = ({ locals }) => ({ account: locals.account, country, locale: locals.locale, theme: locals.theme, rail: locals.rail });
