<script lang="ts">
	import { ScrollText } from '@lucide/svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import { i18n } from '#lib/i18n.js';
	import { local, termsBlocks } from '#lib/shared-content.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t } = $derived(i18n(data.locale));
	const published = $derived(local(data.terms?.text, data.locale));
	const blocks = $derived(termsBlocks(published || t('terms.demo')));
</script>

<svelte:head><title>{t('terms.title')} · VNTI</title></svelte:head>

<div class="grid gap-4 pt-3">
	<PageHeader title={t('terms.title')} icon={ScrollText}>
		{#snippet badges()}{#if published}<Badge variant="outline">{t('terms.version', { version: data.terms?.version ?? 0 })}</Badge>{:else}<Badge variant="warning">{t('terms.demoBadge')}</Badge>{/if}{/snippet}
	</PageHeader>
	<div class="mx-auto grid w-full max-w-3xl gap-3 rounded-[1.5rem] border bg-card p-5 leading-relaxed shadow-soft sm:p-8">
		{#each blocks as block, i (i)}{#if block.heading}<h2 class="mt-3 text-lg font-semibold first:mt-0" dir="auto">{block.text}</h2>{:else}<p class="whitespace-pre-line text-muted-foreground" dir="auto">{block.text}</p>{/if}{/each}
	</div>
</div>
