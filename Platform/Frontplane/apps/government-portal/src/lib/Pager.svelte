<script lang="ts">
	// Previous / next links for a list the API pages (X-Total-Count); keeps the other query parameters.
	import { buttonClass } from '@vnti/ui/button.svelte';
	import { ChevronLeft, ChevronRight } from '@lucide/svelte';
	import { page as current } from '$app/state';
	import { i18n } from '#lib/i18n.js';

	let { page, size, total }: { page: number; size: number; total: number } = $props();
	const { t } = $derived(i18n(current.data.locale));
	const pages = $derived(Math.max(1, Math.ceil(total / size)));
	const link = (n: number) => {
		const q = new URLSearchParams(current.url.search);
		q.set('page', String(n));
		return `?${q}`;
	};
</script>

{#if pages > 1}
	<div class="flex items-center justify-end gap-2 text-sm">
		<span class="text-muted-foreground">{t('runs.page', { page, pages, total })}</span>
		<a class={buttonClass('outline', 'sm')} aria-disabled={page <= 1} href={link(Math.max(1, page - 1))}><ChevronLeft class="size-4 rtl:rotate-180" /></a>
		<a class={buttonClass('outline', 'sm')} aria-disabled={page >= pages} href={link(Math.min(pages, page + 1))}><ChevronRight class="size-4 rtl:rotate-180" /></a>
	</div>
{/if}
