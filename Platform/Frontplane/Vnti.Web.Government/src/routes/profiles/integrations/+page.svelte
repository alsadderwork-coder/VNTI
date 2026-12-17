<script lang="ts">
	import { Cable } from '@lucide/svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Table from '@vnti/ui/table.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t, f } = $derived(i18n(page.data.locale));
	const healthOf = (id: string) => data.health.find((h) => h.adapterId === id);
	const variant = (state: string | undefined) => (state === 'Up' ? 'success' : state === 'Down' ? 'destructive' : state === 'Degraded' ? 'warning' : 'outline');
</script>

<div class="grid gap-4">
	<PageHeader title={t('nav.profiles.integrations')} subtitle={t('prof.int.description')} icon={Cable} />
	<Table columns={[t('prof.int.adapter'), t('prof.int.location'), t('prof.int.timeout'), t('mov.state'), t('prof.int.day'), t('prof.int.lastFailure')]}>
		{#each data.adapters as a (a.id)}
			{@const h = healthOf(a.id)}
			<tr>
				<td><span class="font-medium">{a.name}</span><div class="text-xs text-muted-foreground">{a.operations.join(', ')}</div></td>
				<td>{a.processingLocations.join(', ')}</td>
				<td dir="ltr">{a.timeoutSeconds} s</td>
				<td><Badge variant={variant(h?.state)}>{!h || h.state === 'Unknown' ? t('prof.int.notCalled') : h.state}</Badge></td>
				<td>{#if h?.availabilityPercent24h != null}{t('prof.int.availability', { pct: h.availabilityPercent24h, ok: h.succeeded24h, failed: h.failed24h })}{/if}</td>
				<td>{#if h?.lastFailureAt}{f.dateTime(h.lastFailureAt)} {h.lastError ?? ''}{/if}</td>
			</tr>
		{/each}
	</Table>
</div>
