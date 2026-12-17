<script lang="ts">
	import { Link2, ScrollText, ShieldCheck } from '@lucide/svelte';
	import Card from '@vnti/ui/card.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import type { PageProps } from './$types';

	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';

	let { data }: PageProps = $props();
	const { t } = $derived(i18n(page.data.locale));
</script>

{#snippet values(record: unknown)}
	<dl class="details-grid text-sm" dir="ltr">
		{#each Object.entries((record ?? {}) as Record<string, unknown>) as [name, value] (name)}
			<dt class="text-muted-foreground">{name}</dt>
			<dd class="font-mono text-xs leading-5">{value !== null && typeof value === 'object' ? JSON.stringify(value) : String(value ?? '-')}</dd>
		{/each}
	</dl>
{/snippet}

<div class="grid gap-6">
	<PageHeader title={t('nav.audit')} icon={ScrollText} />
	<Card>
		<CardHeader icon={ShieldCheck}><CardTitle>{t('audit.verify')}</CardTitle><CardDescription>{t('audit.verify.description')}</CardDescription></CardHeader>
		<CardContent>{@render values(data.verify)}</CardContent>
	</Card>
	<Card>
		<CardHeader icon={Link2}><CardTitle>{t('audit.head')}</CardTitle><CardDescription>{t('audit.head.description')}</CardDescription></CardHeader>
		<CardContent>{@render values(data.head)}</CardContent>
	</Card>
</div>
