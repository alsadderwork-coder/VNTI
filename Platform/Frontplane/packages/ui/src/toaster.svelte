<script lang="ts">
	import { Toaster } from 'svelte-sonner';

	/** Toasts (svelte-sonner), at the top on the reading side's end (top right; top left in Arabic). Place once in the root layout. */
	let { dir = 'ltr', theme = 'light' }: { dir?: 'ltr' | 'rtl'; theme?: 'light' | 'dark' } = $props();
</script>

<Toaster richColors closeButton position={dir === 'rtl' ? 'top-left' : 'top-right'} {dir} {theme} />
