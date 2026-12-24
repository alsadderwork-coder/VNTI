<script lang="ts">
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Pagination from '@vnti/ui/pagination.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { Receipt } from '@lucide/svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t, f, country, status } = $derived(i18n(data.locale));
	const statuses = ['open', 'paid', 'failed', 'refunded', 'partially-refunded', 'disputed', 'charged-back'];
	const field = 'h-9 rounded-md border bg-background px-3 text-sm';
	const href = (page: number) => {
		const q = new URLSearchParams({ ...(data.filter.country ? { country: data.filter.country } : {}), ...(data.filter.status ? { status: data.filter.status } : {}), page: String(page) });
		return `/payments?${q}`;
	};
	const tone = (s: string) => (s === 'paid' ? 'success' : s === 'open' ? 'secondary' : s === 'failed' || s === 'charged-back' ? 'destructive' : 'warning');
</script>

<PageHeader title={t('pay.title')} subtitle={t('pay.lead')} icon={Receipt} />

<form method="GET" class="mt-4 flex flex-wrap items-end gap-3 rounded-xl border bg-card p-4">
	<label class="grid gap-1 text-sm">{t('common.country')}
		<select name="country" class={field} value={data.filter.country}>
			<option value="">{t('common.all')}</option>
			{#each data.countries as c (c.code)}<option value={c.code}>{country(c.code) || c.code}</option>{/each}
		</select>
	</label>
	<label class="grid gap-1 text-sm">{t('common.status')}
		<select name="status" class={field} value={data.filter.status}>
			<option value="">{t('common.all')}</option>
			{#each statuses as s (s)}<option value={s}>{status(s)}</option>{/each}
		</select>
	</label>
	<Button type="submit" size="sm">{t('common.filter')}</Button>
</form>

<div class="mt-4 grid gap-4">
	{#if data.items.length === 0}
		<EmptyState title={t('pay.empty')} icon={Receipt} />
	{:else}
		<Table columns={[t('common.date'), t('common.country'), t('pay.application'), t('pay.lines'), { label: t('common.amount'), end: true }, t('common.status')]}>
			{#each data.items as p (p.id)}
				<tr>
					<td>{f.dateTime(p.createdAt)}</td>
					<td><span class="font-mono text-xs">{p.country}</span> {country(p.country)}</td>
					<td class="font-mono text-xs">{p.applicationNumber ?? '·'}</td>
					<td>
						<ul class="text-xs text-muted-foreground">
							{#each p.lines as l (l.code)}<li>{l.label} · {t(`recipient.${l.recipient === 'platform' ? 'platform' : 'government'}`)} · {f.money(l.amount, p.currency)}</li>{/each}
						</ul>
					</td>
					<td class="end font-medium">{f.money(p.amount, p.currency)}{#if p.refunded > 0}<span class="block text-xs text-muted-foreground">{t('pay.refunded')} {f.money(p.refunded, p.currency)}</span>{/if}</td>
					<td><Badge variant={tone(p.status)}>{status(p.status)}</Badge></td>
				</tr>
			{/each}
		</Table>
		<Pagination page={data.page} pages={data.pages} {href} summary={t('ui.showing', { from: (data.page - 1) * data.pageSize + 1, to: (data.page - 1) * data.pageSize + data.items.length, total: data.total })} labels={{ nav: t('ui.pages'), previous: t('ui.previousPage'), next: t('ui.nextPage') }} />
	{/if}
</div>
