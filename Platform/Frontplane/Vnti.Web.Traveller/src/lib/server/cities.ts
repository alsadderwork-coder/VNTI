import { api } from './api.js';
import type { Cities } from '#lib/types.js';

/** ADR-098: the cities each member country keeps, by its three-letter code. Empty when they cannot be read: the city is then typed. */
export const cities = (): Promise<Cities> => api.anonymous<Cities>('/cities').then((r) => (r.ok && r.body && typeof r.body === 'object' ? r.body : {}), () => ({}));
