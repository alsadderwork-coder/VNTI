<script lang="ts">
	import { Toaster } from 'svelte-sonner';

	/** Toasts (svelte-sonner). Place once in the root layout; call toast() from svelte-sonner anywhere. */
	let { dir = 'ltr', theme = 'light' }: { dir?: 'ltr' | 'rtl'; theme?: 'light' | 'dark' } = $props();
</script>

<Toaster richColors closeButton position={dir === 'rtl' ? 'bottom-left' : 'bottom-right'} {dir} {theme} />
