<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { History, ChevronLeft, ChevronRight } from '@lucide/svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t, f, status } = $derived(i18n(page.data.locale));
	const pages = $derived(Math.max(1, Math.ceil(data.runs.total / data.runs.size)));
	const link = (n: number) => {
		const q = new URLSearchParams(page.url.search);
		q.set('page', String(n));
		return `?${q}`;
	};
	const statuses = ['Running', 'WaitingExternal', 'WaitingHuman', 'Completed', 'Failed'];
	const variant = (s: string) => (s === 'Completed' ? 'success' : s === 'Failed' ? 'destructive' : s === 'WaitingHuman' ? 'warning' : 'secondary');
</script>

<div class="grid gap-6">
	<PageHeader title={t('nav.runs')} subtitle={t('runs.description')} icon={History} />
	<Card class="p-4">
		<form method="GET" class="grid gap-3 sm:grid-cols-2 lg:grid-cols-6">
			<label class="grid gap-1 text-xs font-medium">{t('apps.product')}<input name="product" class="h-9 rounded-md border bg-background px-2 text-sm" value={data.filter.product ?? ''} /></label>
			<label class="grid gap-1 text-xs font-medium">{t('apps.status')}
				<select name="status" class="h-9 rounded-md border bg-background px-2 text-sm" value={data.filter.status ?? ''}>
					<option value="">{t('runs.any')}</option>
					{#each statuses as s (s)}<option value={s}>{status(s)}</option>{/each}
				</select>
			</label>
			<label class="grid gap-1 text-xs font-medium">{t('runs.step')}<input name="step" class="h-9 rounded-md border bg-background px-2 text-sm font-mono" value={data.filter.step ?? ''} /></label>
			<label class="grid gap-1 text-xs font-medium">{t('runs.from')}<input type="date" name="from" class="h-9 rounded-md border bg-background px-2 text-sm" value={data.filter.from ?? ''} /></label>
			<label class="grid gap-1 text-xs font-medium">{t('runs.to')}<input type="date" name="to" class="h-9 rounded-md border bg-background px-2 text-sm" value={data.filter.to ?? ''} /></label>
			<div class="flex items-end gap-2"><Button type="submit" size="sm">{t('runs.filter')}</Button><a class={buttonClass('ghost', 'sm')} href="/workflows/runs">{t('runs.clear')}</a></div>
		</form>
	</Card>
	{#if !data.runs.items.length}
		<EmptyState icon={History} title={t('runs.empty')} />
	{:else}
		<Card class="overflow-x-auto p-0">
			<table class="w-full text-sm">
				<thead class="bg-muted/50 text-start text-xs text-muted-foreground">
					<tr><th class="px-4 py-2 text-start">{t('runs.application')}</th><th class="text-start">{t('apps.product')}</th><th class="text-start">{t('apps.status')}</th><th class="text-start">{t('runs.step')}</th><th class="text-start">{t('runs.started')}</th><th class="text-start">{t('runs.updated')}</th></tr>
				</thead>
				<tbody class="stagger">
					{#each data.runs.items as r (r.id)}
						<tr class="border-t transition hover:bg-muted/40">
							<td class="px-4 py-2"><a class="font-mono text-primary hover:underline" href={`/workflows/runs/${r.id}`}>{r.applicationNumber}</a></td>
							<td><code class="text-xs">{r.productCode}</code> v{r.productVersion}</td>
							<td><Badge variant={variant(r.status)}>{status(r.status)}</Badge></td>
							<td class="font-mono text-xs">{r.currentStepId}</td>
							<td class="text-xs">{f.dateTime(r.startedAt)}</td>
							<td class="text-xs">{f.dateTime(r.updatedAt)}</td>
						</tr>
					{/each}
				</tbody>
			</table>
		</Card>
		<div class="flex items-center justify-end gap-2 text-sm">
			<span class="text-muted-foreground">{t('runs.page', { page: data.runs.page, pages, total: data.runs.total })}</span>
			<a class={buttonClass('outline', 'sm')} aria-disabled={data.runs.page <= 1} href={link(Math.max(1, data.runs.page - 1))}><ChevronLeft class="size-4 rtl:rotate-180" /></a>
			<a class={buttonClass('outline', 'sm')} aria-disabled={data.runs.page >= pages} href={link(Math.min(pages, data.runs.page + 1))}><ChevronRight class="size-4 rtl:rotate-180" /></a>
		</div>
	{/if}
</div>
