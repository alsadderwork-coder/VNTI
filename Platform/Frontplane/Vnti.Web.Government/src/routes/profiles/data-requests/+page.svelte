<script lang="ts">
	import FilterCard from '@vnti/ui/filter-card.svelte';
	import DateRange from '#lib/DateRange.svelte';
	import { Inbox } from '@lucide/svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import DecideForm from '#lib/profiles/DecideForm.svelte';
	import OpenToggle from '#lib/profiles/OpenToggle.svelte';
	import PersonTable from '#lib/profiles/PersonTable.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f } = $derived(i18n(page.data.locale));
</script>

<div class="grid gap-4">
	<PageHeader title={t('nav.profiles.dataRequests')} subtitle={t('prof.dsr.description')} icon={Inbox}>
		{#snippet actions()}<OpenToggle all={data.all} />{/snippet}
	</PageHeader>
	<FilterCard submitLabel={t('ui.search')} resetLabel={t('ui.reset')} resetHref="/profiles/data-requests">
		{#if data.all}<input type="hidden" name="all" value="1" />{/if}
		<DateRange range={data.range} />
	</FilterCard>
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	{#if data.requests.length === 0}<EmptyState title={t('prof.none')} icon={Inbox} />{/if}
	{#each data.requests as r (r.id)}
		<Card>
			<CardHeader icon={Inbox}>
				<CardTitle>{t('prof.dsr.requested', { kind: r.kind, when: f.dateTime(r.createdAt) })}</CardTitle>
				{#snippet actions()}<Badge variant={r.status === 'Open' ? 'warning' : 'outline'}>{r.status}</Badge>{/snippet}
			</CardHeader>
			<CardContent class="grid gap-3">
				<p class="text-sm break-words">{t('prof.travellerReason', { reason: r.reason })}</p>
				{#if r.kind === 'Correction' && r.proposed}
					<PersonTable current={r.current} proposed={r.proposed} />
				{:else if r.current}
					<p class="text-sm text-muted-foreground">{t('prof.dsr.profile', { name: `${r.current.givenNames} ${r.current.surname}`, born: r.current.dateOfBirth, nationality: r.current.nationality })}</p>
				{/if}
				{#if r.status === 'Open'}
					<DecideForm id={r.id} noteLabel={t('prof.dsr.note')} options={[['approve', t('prof.approve')], ['reject', t('prof.reject')]]} />
				{:else}
					<p class="text-sm text-muted-foreground">{t('prof.resolvedBy', { who: r.decidedBy ?? '-', note: r.decisionNote ?? '' })}</p>
				{/if}
			</CardContent>
		</Card>
	{/each}
</div>
