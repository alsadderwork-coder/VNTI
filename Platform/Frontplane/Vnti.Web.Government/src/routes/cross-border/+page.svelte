<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import { Globe } from '@lucide/svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import FilterLinks from '@vnti/ui/filter-links.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt, status, scope } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
	const scopes = (values: string[]) => values.map(scope).join(t('common.listSeparator'));
</script>

<div class="grid gap-4">
	<PageHeader title={t('xb.title')} subtitle={t('xb.description')} icon={Globe} />
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	<FilterLinks label={t('ui.filters')} items={[{ label: t('xb.pendingOnly'), href: '/cross-border', active: !data.all }, { label: t('xb.showDecided'), href: '/cross-border?all=1', active: !!data.all }]} />

	{#each data.requests as r (r.id)}
		<Card>
			<CardHeader>
				<CardTitle>{t('xb.from', { country: r.counterpartCountry, number: r.applicationNumber })}</CardTitle>
				<CardDescription>{t('xb.received', { when: when(r.requestedAt) })}</CardDescription>
				{#snippet actions()}<Badge variant={(r.status === 'Pending' ? 'warning' : 'outline') as never}>{status(r.status)}</Badge>{/snippet}
			</CardHeader>
			<CardContent class="grid gap-4 text-sm">
				<dl class="details-grid">
					<dt class="text-muted-foreground">{t('case.ask.purpose')}</dt><dd><bdi>{r.purpose}</bdi></dd>
					<dt class="text-muted-foreground">{t('case.ask.legalBasis')}</dt><dd><bdi>{r.legalBasis}</bdi></dd>
					<dt class="text-muted-foreground">{t('xb.askedFor')}</dt><dd>{scopes(r.scope)}</dd>
					<dt class="text-muted-foreground">{t('xb.requestedBy')}</dt><dd class="font-mono text-xs leading-5">{r.requestedBy}</dd>
				</dl>
				{#if r.status === 'Pending'}
					<form method="POST" action="?/decide" class="grid gap-4 border-t pt-4">
						<input type="hidden" name="id" value={r.id} />
						<fieldset class="grid gap-2">
							<legend class="mb-2 font-medium">{t('xb.scopes')}</legend>
							{#each r.scope as sc (sc)}
								<label class="flex items-center gap-2"><input type="checkbox" name="scope" value={sc} /> {scope(sc)} ({r.availableRecords?.[sc] ?? 0})</label>
							{/each}
						</fieldset>
						<div class="grid gap-4 sm:grid-cols-[14rem_minmax(0,1fr)]">
							<Label>{t('xb.decision')}
								<Select name="decision">
									<option value="release">{t('xb.release')}</option>
									<option value="refuse">{t('xb.refuse')}</option>
								</Select>
							</Label>
							<Label>{t('xb.note')}<Input name="note" required maxlength={500} /></Label>
						</div>
						<div><Button type="submit" class="max-sm:w-full">{t('xb.record')}</Button></div>
					</form>
				{:else}
					<p class="text-muted-foreground">
						{status(r.status)} {when(r.decidedAt)}{r.releasedScope.length ? `: ${scopes(r.releasedScope)}` : ''}. {r.decisionNote ?? ''}
					</p>
				{/if}
			</CardContent>
		</Card>
	{:else}
		<EmptyState icon={Globe} title={t('xb.none')} />
	{/each}
</div>
