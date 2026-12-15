// See https://svelte.dev/docs/kit/types#app.d.ts
declare global {
	namespace App {
		interface Locals {
			account: { id: string; email: string; displayName: string; role: string } | null;
			locale: import('@vnti/ui/i18n').Locale;
			theme: import('@vnti/ui/theme').Theme;
			rail: boolean;
		}
	}
}

export {};
