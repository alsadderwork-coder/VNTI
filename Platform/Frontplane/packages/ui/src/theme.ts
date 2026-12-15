/** Theme and sidebar preferences (ADR-038). Read by the server so the first paint already matches. */
export type Theme = 'light' | 'dark';
export const themeCookie = 'vnti-theme';
export const sidebarCookie = 'vnti-sidebar';

export const resolveTheme = (value: string | undefined): Theme => (value === 'dark' ? 'dark' : 'light');
export const resolveRail = (value: string | undefined): boolean => value === 'rail';
