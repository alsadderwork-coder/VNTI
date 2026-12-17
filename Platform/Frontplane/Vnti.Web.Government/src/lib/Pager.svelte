<script lang="ts">
	// Numbered pages for a list the API pages (X-Total-Count); keeps the other query parameters.
	import Pagination from '@vnti/ui/pagination.svelte';
	import { page as current } from '$app/state';
	import { i18n } from '#lib/i18n.js';

	let { page, size, total }: { page: number; size: number; total: number } = $props();
	const { t } = $derived(i18n(current.data.locale));
	const pages = $derived(Math.max(1, Math.ceil(total / size)));
	const href = (n: number) => {
		const q = new URLSearchParams(current.url.search);
		q.set('page', String(n));
		return `?${q}`;
	};
</script>

{#if total > 0}
	<Pagination
		{page}
		{pages}
		{href}
		summary={t('ui.showing', { from: Math.min(total, (page - 1) * size + 1), to: Math.min(total, page * size), total })}
		labels={{ nav: t('ui.pages'), previous: t('ui.previousPage'), next: t('ui.nextPage') }} />
{/if}
