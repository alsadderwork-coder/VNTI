<script lang="ts">
	import FilterCard from '@vnti/ui/filter-card.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Pager from '#lib/Pager.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { History } from '@lucide/svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t, f, status } = $derived(i18n(page.data.locale));
	const statuses = ['Running', 'WaitingExternal', 'WaitingHuman', 'Completed', 'Failed'];
	const variant = (s: string) => (s === 'Completed' ? 'success' : s === 'Failed' ? 'destructive' : s === 'WaitingHuman' ? 'warning' : 'secondary');
</script>

<div class="grid gap-6">
	<PageHeader title={t('nav.runs')} subtitle={t('runs.description')} icon={History} />
	<FilterCard submitLabel={t('runs.filter')} resetLabel={t('runs.clear')} resetHref="/workflows/runs">
			<Label>{t('apps.product')}<Input name="product" value={data.filter.product ?? ''} /></Label>
			<Label>{t('apps.status')}
				<Select name="status" value={data.filter.status ?? ''}>
					<option value="">{t('runs.any')}</option>
					{#each statuses as s (s)}<option value={s}>{status(s)}</option>{/each}
				</Select>
			</Label>
			<Label>{t('runs.step')}<Input name="step" class="font-mono" value={data.filter.step ?? ''} /></Label>
			<Label>{t('runs.from')}<Input type="date" name="from" value={data.filter.from ?? ''} /></Label>
			<Label>{t('runs.to')}<Input type="date" name="to" value={data.filter.to ?? ''} /></Label>
	</FilterCard>
	{#if !data.runs.items.length}
		<EmptyState icon={History} title={t('runs.empty')} />
	{:else}
		<Table columns={[t('runs.application'), t('apps.product'), t('apps.status'), t('runs.step'), t('runs.started'), t('runs.updated')]}>
					{#each data.runs.items as r (r.id)}
						<tr>
							<td><a class="font-mono text-primary hover:underline" href={`/workflows/runs/${r.id}`}>{r.applicationNumber}</a></td>
							<td><code class="text-xs">{r.productCode}</code> v{r.productVersion}</td>
							<td><Badge variant={variant(r.status)}>{status(r.status)}</Badge></td>
							<td class="font-mono text-xs">{r.currentStepId}</td>
							<td class="text-xs">{f.dateTime(r.startedAt)}</td>
							<td class="text-xs">{f.dateTime(r.updatedAt)}</td>
						</tr>
					{/each}
		</Table>
		<Pager page={data.runs.page} size={data.runs.size} total={data.runs.total} />
	{/if}
</div>
