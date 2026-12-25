<script lang="ts">
	import { IdCard } from '@lucide/svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import DecideForm from '#lib/profiles/DecideForm.svelte';
	import ProfilePhotos from '#lib/profiles/ProfilePhotos.svelte';
	import OpenToggle from '#lib/profiles/OpenToggle.svelte';
	import PassportPagePicture from '#lib/profiles/PassportPagePicture.svelte';
	import PersonTable from '#lib/profiles/PersonTable.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f } = $derived(i18n(page.data.locale));
</script>

<div class="grid gap-4">
	<PageHeader title={t('nav.profiles.continuity')} subtitle={t('prof.cont.description')} icon={IdCard}>
		{#snippet actions()}<OpenToggle all={data.all} />{/snippet}
	</PageHeader>
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	{#if data.cases.length === 0}<EmptyState title={t('prof.none')} icon={IdCard} />{/if}
	{#each data.cases as c (c.id)}
		<Card>
			<CardHeader icon={IdCard}>
				<CardTitle>{t('prof.cont.opened', { change: c.change, when: f.dateTime(c.createdAt) })}</CardTitle>
				{#snippet actions()}<Badge variant={c.status === 'Review' ? 'warning' : 'outline'}>{c.status}</Badge>{/snippet}
			</CardHeader>
			<CardContent class="grid gap-3">
				{#if c.reason}<p class="text-sm">{t('prof.travellerReason', { reason: c.reason })}</p>{/if}
				<PersonTable current={c.current} proposed={c.proposed} />
				{#if c.photos?.length}<ProfilePhotos travellerId={c.travellerId} photos={c.photos} />{/if}
				{#if c.document}
					<p class="text-sm text-muted-foreground" dir="auto">{t('prof.cont.document', { type: c.document.documentType, country: c.document.issuingCountry, number: c.document.numberMasked, expires: c.document.expiresOn, chip: c.document.chipStatus })}</p>
				{/if}
				{#if c.document?.withoutChip && c.status === 'Review'}<PassportPagePicture documentId={c.document.id} />{/if}
				{#if c.findings.length}
					<ul class="list-disc ps-5 text-sm">{#each c.findings as finding (finding)}<li>{finding}</li>{/each}</ul>
				{/if}
				{#if c.status === 'Review'}
					<DecideForm id={c.id} noteLabel={t('prof.noteAudited')} options={[['approve', t('prof.cont.approve')], ['reject', t('prof.reject')]]} />
				{:else if c.resolvedBy}
					<p class="text-sm text-muted-foreground">{t('prof.resolvedBy', { who: c.resolvedBy, note: c.decisionNote ?? '' })}</p>
				{/if}
			</CardContent>
		</Card>
	{/each}
</div>
