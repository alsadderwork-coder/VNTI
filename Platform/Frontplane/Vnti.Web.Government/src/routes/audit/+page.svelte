<script lang="ts">
	import { Link2, ScrollText, ShieldCheck } from '@lucide/svelte';
	import Card from '@vnti/ui/card.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import FilterCard from '@vnti/ui/filter-card.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import DateRange from '#lib/DateRange.svelte';
	import Staff from '#lib/Staff.svelte';
	import Pager from '#lib/Pager.svelte';
	import type { PageProps } from './$types';

	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';

	let { data }: PageProps = $props();
	const { t, f } = $derived(i18n(page.data.locale));
</script>

{#snippet values(record: unknown)}
	<dl class="details-grid text-sm" dir="ltr">
		{#each Object.entries((record ?? {}) as Record<string, unknown>) as [name, value] (name)}
			<dt class="text-muted-foreground">{name}</dt>
			<dd class="font-mono text-xs leading-5">{value !== null && typeof value === 'object' ? JSON.stringify(value) : String(value ?? '-')}</dd>
		{/each}
	</dl>
{/snippet}

<div class="grid gap-4">
	<PageHeader title={t('nav.audit')} icon={ScrollText} />
	<FilterCard submitLabel={t('ui.search')} resetLabel={t('ui.reset')} resetHref="/audit">
		<DateRange range={data.range} />
		<Label>{t('audit.action')}<Input name="action" value={data.action} class="font-mono" /></Label>
	</FilterCard>
	<Table columns={[t('audit.when'), t('audit.who'), t('audit.action'), t('audit.target'), t('audit.outcome'), t('audit.reason')]}>
		{#each data.entries as e (e.sequence)}
			<tr>
				<td class="whitespace-nowrap">{f.dateTime(e.occurredAt)}</td>
				<td><Staff who={e.actor} /></td>
				<td class="font-mono text-xs">{e.action}</td>
				<td class="font-mono text-xs">{e.targetType ?? ''} {e.targetId ?? ''}</td>
				<td><Badge variant={e.outcome === 'Succeeded' ? 'secondary' : 'destructive'}>{e.outcome}</Badge></td>
				<td class="text-xs">{e.reason ?? ''}</td>
			</tr>
		{:else}
			<tr><td colspan="6" class="py-5 text-center text-muted-foreground">{t('audit.none')}</td></tr>
		{/each}
	</Table>
	<Pager page={data.pageNumber} size={50} total={data.total} />
	<Card>
		<CardHeader icon={ShieldCheck}><CardTitle>{t('audit.verify')}</CardTitle><CardDescription>{t('audit.verify.description')}</CardDescription></CardHeader>
		<CardContent>{@render values(data.verify)}</CardContent>
	</Card>
	<Card>
		<CardHeader icon={Link2}><CardTitle>{t('audit.head')}</CardTitle><CardDescription>{t('audit.head.description')}</CardDescription></CardHeader>
		<CardContent>{@render values(data.head)}</CardContent>
	</Card>
</div>
