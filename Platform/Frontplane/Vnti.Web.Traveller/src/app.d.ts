// See https://svelte.dev/docs/kit/types#app.d.ts
declare global {
	namespace App {
		interface Locals {
			account: { id: string; email: string; displayName: string; role: string } | null;
			/** ADR-063: the first application was sent. Null when the server could not be asked. */
			applied: boolean | null;
			locale: import('@vnti/ui/i18n').Locale;
			theme: import('@vnti/ui/theme').Theme;
			rail: boolean;
		}
	}
}

export {};
