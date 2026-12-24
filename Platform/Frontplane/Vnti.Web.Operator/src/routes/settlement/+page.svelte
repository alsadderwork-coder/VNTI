<script lang="ts">
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { Landmark } from '@lucide/svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, country, status } = $derived(i18n(data.locale));
</script>

<PageHeader title={t('set.title')} subtitle={t('set.lead')} icon={Landmark} />

{#if form?.error}<Alert variant="destructive" formError class="mt-4">{form.error}</Alert>{/if}
<Alert class="mt-4">{t('set.splitNote')}</Alert>

<section class="mt-4">
	<h2 class="text-lg font-semibold">{t('set.open')}</h2>
	{#if data.open.length === 0}
		<p class="mt-2 text-sm text-muted-foreground">{t('set.openEmpty')}</p>
	{:else}
		<Table class="mt-3" columns={[t('common.country'), t('set.period'), t('set.entries'), { label: t('set.governmentNet'), end: true }, { label: t('set.platformNet'), end: true }, { label: t('ui.actions'), actions: true }]}>
			{#each data.open as o (o.country + o.currency)}
				<tr>
					<td><span class="font-mono text-xs">{o.country}</span> {country(o.country)}</td>
					<td>{f.date(o.from)} · {f.date(o.to)}</td>
					<td>{o.entries}</td>
					<td class="end font-semibold">{f.money(o.governmentNet, o.currency)}</td>
					<td class="end">{f.money(o.platformNet, o.currency)}</td>
					<td class="end">
						{#if data.canManage}
							<form method="POST" action="?/prepare">
								<input type="hidden" name="country" value={o.country} />
								<input type="hidden" name="currency" value={o.currency} />
								<Button type="submit" size="sm">{t('set.prepare')}</Button>
							</form>
						{/if}
					</td>
				</tr>
			{/each}
		</Table>
	{/if}
</section>

<section class="mt-5">
	<h2 class="text-lg font-semibold">{t('set.statements')}</h2>
	{#if data.statements.length === 0}
		<EmptyState title={t('set.statementsEmpty')} icon={Landmark} />
	{:else}
		<Table class="mt-3" columns={[t('common.date'), t('common.country'), t('set.period'), { label: t('set.governmentNet'), end: true }, t('common.status'), { label: t('ui.actions'), actions: true }]}>
			{#each data.statements as s (s.id)}
				<tr>
					<td>{f.dateTime(s.preparedAt)}</td>
					<td><span class="font-mono text-xs">{s.country}</span> {country(s.country)}</td>
					<td>{f.date(s.from)} · {f.date(s.to)}</td>
					<td class="end font-semibold">{f.money(s.governmentNet, s.currency)}</td>
					<td><Badge variant={s.status === 'settled' ? 'success' : 'warning'}>{status(s.status)}</Badge></td>
					<td class="end"><a class="text-primary hover:underline" href={`/settlement/${s.id}`}>{t('common.open')}</a></td>
				</tr>
			{/each}
		</Table>
	{/if}
</section>
