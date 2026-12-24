<script lang="ts">
	import FilterCard from '@vnti/ui/filter-card.svelte';
	import DateRange from '#lib/DateRange.svelte';
	import { Copy } from '@lucide/svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Table from '@vnti/ui/table.svelte';
	import DecideForm from '#lib/profiles/DecideForm.svelte';
	import ProfilePhotos from '#lib/profiles/ProfilePhotos.svelte';
	import OpenToggle from '#lib/profiles/OpenToggle.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f } = $derived(i18n(page.data.locale));
</script>

<div class="grid gap-4">
	<PageHeader title={t('nav.profiles.duplicates')} subtitle={t('prof.dup.description')} icon={Copy}>
		{#snippet actions()}<OpenToggle all={data.all} />{/snippet}
	</PageHeader>
	<FilterCard submitLabel={t('ui.search')} resetLabel={t('ui.reset')} resetHref="/profiles/duplicates">
		{#if data.all}<input type="hidden" name="all" value="1" />{/if}
		<DateRange range={data.range} />
	</FilterCard>
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	{#if data.cases.length === 0}
		<EmptyState title={t('prof.none')} icon={Copy} />
	{/if}
	{#each data.cases as c (c.id)}
		<Card>
			<CardHeader icon={Copy}>
				<CardTitle>{t('prof.dup.raised', { when: f.dateTime(c.createdAt) })}</CardTitle>
				{#snippet actions()}<Badge variant={c.status === 'Open' || c.status === 'PendingConfirmation' ? 'warning' : 'outline'}>{c.status === 'PendingConfirmation' ? t('prof.dup.awaitingSecond') : c.status}</Badge>{/snippet}
			</CardHeader>
			<CardContent class="grid gap-3">
				<p class="text-sm text-muted-foreground">{t('prof.dup.score', { score: c.score.toFixed(3) })}</p>
				<Table columns={[t('prof.profile'), t('prof.name'), t('prof.dateOfBirth'), t('prof.nationality'), t('prof.profileStatus')]}>
					{#each [[t('prof.dup.new'), c.traveller], [t('prof.dup.existing'), c.candidate]] as const as [label, p] (label)}
						<tr><td class="font-medium">{label}</td><td>{p.name ?? '-'}</td><td dir="ltr">{p.dateOfBirth ?? '-'}</td><td>{p.nationality ?? '-'}</td><td>{p.status}</td></tr>
					{/each}
				</Table>
				<div class="flex flex-wrap gap-x-10 gap-y-3">
					<ProfilePhotos title={t('prof.dup.new')} travellerId={c.traveller.travellerId} photos={c.traveller.photos ?? []} />
					<ProfilePhotos title={t('prof.dup.existing')} travellerId={c.candidate.travellerId} photos={c.candidate.photos ?? []} />
				</div>
				{#if c.status === 'PendingConfirmation'}
					<p class="text-sm">{t('prof.dup.proposed', { who: c.proposedBy === data.self ? t('prof.you') : (c.proposedBy ?? '-'), reason: c.proposedReason ?? '' })}</p>
				{/if}
				{#if c.status === 'Open' || (c.status === 'PendingConfirmation' && c.proposedBy !== data.self)}
					<DecideForm
						id={c.id}
						noteName="reason"
						noteLabel={t('common.reasonAudited')}
						options={[['distinct', t('prof.dup.distinct')], ['duplicate', c.status === 'Open' ? t('prof.dup.propose') : t('prof.dup.confirm')]]} />
				{:else if c.status === 'PendingConfirmation'}
					<p class="text-sm text-muted-foreground">{t('prof.dup.waiting')}</p>
				{/if}
				{#if c.status === 'ClearedDistinct' || c.status === 'ConfirmedDuplicate'}
					<p class="text-sm text-muted-foreground">{t('prof.resolvedBy', { who: c.resolvedBy ?? '-', note: c.reason ?? '' })}</p>
				{/if}
			</CardContent>
		</Card>
	{/each}
</div>
