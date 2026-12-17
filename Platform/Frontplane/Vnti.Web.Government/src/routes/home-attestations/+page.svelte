<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import { Stamp } from '@lucide/svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import FilterLinks from '@vnti/ui/filter-links.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
</script>

<div class="grid gap-4">
	<PageHeader title={t('ha.title')} subtitle={t('ha.description')} icon={Stamp} />
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}

	<FilterLinks label={t('ui.filters')} items={[{ label: t('ha.pendingOnly'), href: '/home-attestations', active: !data.all }, { label: t('ha.showDecided'), href: '/home-attestations?all=1', active: !!data.all }]} />

	{#each data.cases as c (c.id)}
		<Card>
			<CardHeader>
				<CardTitle dir="auto">{c.applicantName}</CardTitle>
				<CardDescription>{t('ha.received', { when: when(c.receivedAt) })}</CardDescription>
				{#snippet actions()}<Badge variant={(c.status === 'Pending' ? 'warning' : c.status === 'Issued' ? 'success' : 'outline') as never}>{status(c.status)}</Badge>{/snippet}
			</CardHeader>
			<CardContent class="grid gap-3 text-sm">
				<div class="details-grid">
					<div class="text-muted-foreground">{t('case.dateOfBirth')}</div><div>{c.dateOfBirth}</div>
					<div class="text-muted-foreground">{t('apps.nationality')}</div><div>{c.nationality}</div>
					<div class="text-muted-foreground">{t('case.document')}</div><div class="font-mono"><bdi dir="ltr">{c.documentIssuingCountry} {c.documentNumber}</bdi></div>
					<div class="text-muted-foreground">{t('case.expires')}</div><div>{c.documentExpiresOn}</div>
					<div class="text-muted-foreground">{t('case.chip')}</div><div>{status(c.chipStatus)}</div>
					<div class="text-muted-foreground">{t('ha.evidence')}</div>
					<div>{#each c.evidence as e, i (i)}<div>{e.kind}: {status(e.outcome)}{e.confidence != null ? ` (${e.confidence})` : ''} · {e.provider}</div>{:else}-{/each}</div>
					{#if c.decidedAt}
						<div class="text-muted-foreground">{t('ha.decided')}</div><div>{when(c.decidedAt)} · <span class="font-mono text-xs">{c.decidedBy}</span>{c.reason ? ` · ${c.reason}` : ''}</div>
					{/if}
					{#if c.expiresAt}<div class="text-muted-foreground">{t('ha.expires')}</div><div>{when(c.expiresAt)}</div>{/if}
				</div>
				{#if c.status === 'Pending'}
					<div class="grid gap-6 border-t pt-4 sm:grid-cols-2">
						<form method="POST" action="?/issue" class="grid content-start gap-3">
							<input type="hidden" name="id" value={c.id} />
							<Label>{t('ha.validityDays')}<Input name="validityDays" type="number" min="1" max="1826" /></Label>
							<Label>{t('ha.note')}<Input name="note" maxlength={500} /></Label>
							<div><Button type="submit" class="max-sm:w-full">{t('ha.issue')}</Button></div>
						</form>
						<form method="POST" action="?/refuse" class="grid content-start gap-3">
							<input type="hidden" name="id" value={c.id} />
							<Label>{t('ha.reason')}<Input name="reason" required maxlength={1000} /></Label>
							<div><Button type="submit" variant="outline" class="max-sm:w-full">{t('ha.refuse')}</Button></div>
						</form>
					</div>
				{:else if c.status === 'Issued'}
					<form method="POST" action="?/revoke" class="grid items-end gap-3 border-t pt-4 sm:grid-cols-[minmax(0,1fr)_auto]">
						<input type="hidden" name="id" value={c.id} />
						<Label>{t('ha.reason')}<Input name="reason" required maxlength={1000} /></Label>
						<Button type="submit" variant="destructive">{t('ha.revoke')}</Button>
					</form>
				{/if}
			</CardContent>
		</Card>
	{:else}
		<EmptyState icon={Stamp} title={t('ha.none')} />
	{/each}
</div>
