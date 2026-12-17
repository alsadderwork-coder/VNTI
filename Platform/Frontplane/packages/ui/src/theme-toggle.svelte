<script lang="ts">
	import { Moon, Sun } from '@lucide/svelte';

	/**
	 * Light or dark (ADR-038). The class on <html> changes at once; the cookie lets the server render the same
	 * theme on the next page, so there is no flash. No script runs before paint.
	 */
	let { theme = $bindable<'light' | 'dark'>('light'), label = 'Theme' }: { theme?: 'light' | 'dark'; label?: string } = $props();

	function toggle() {
		theme = theme === 'dark' ? 'light' : 'dark';
		const apply = () => document.documentElement.classList.toggle('dark', theme === 'dark');
		const doc = document as Document & { startViewTransition?: (cb: () => void) => unknown };
		if (doc.startViewTransition && !matchMedia('(prefers-reduced-motion: reduce)').matches) doc.startViewTransition(apply);
		else apply();
		document.cookie = `vnti-theme=${theme}; path=/; max-age=31536000; samesite=lax`;
	}
</script>

<button type="button" class="relative inline-flex size-9 items-center justify-center rounded-full text-muted-foreground transition-colors hover:bg-card hover:text-foreground" aria-label={label} title={label} onclick={toggle}>
	<Sun class="size-4 transition-all duration-300 dark:-rotate-90 dark:scale-0" />
	<Moon class="absolute size-4 rotate-90 scale-0 transition-all duration-300 dark:rotate-0 dark:scale-100" />
</button>
