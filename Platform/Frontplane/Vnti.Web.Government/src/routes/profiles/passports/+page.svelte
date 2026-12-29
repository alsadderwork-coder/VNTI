<script lang="ts">
	import { BookUser } from '@lucide/svelte';
	import FilterCard from '@vnti/ui/filter-card.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import DateRange from '#lib/DateRange.svelte';
	import DecideForm from '#lib/profiles/DecideForm.svelte';
	import OpenToggle from '#lib/profiles/OpenToggle.svelte';
	import PassportPagePicture from '#lib/profiles/PassportPagePicture.svelte';
	import ProfilePhotos from '#lib/profiles/ProfilePhotos.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, status } = $derived(i18n(page.data.locale));
</script>

<div class="grid gap-4">
	<PageHeader title={t('nav.profiles.passports')} subtitle={t('prof.pass.description')} icon={BookUser}>
		{#snippet actions()}<OpenToggle all={data.all} />{/snippet}
	</PageHeader>
	<FilterCard submitLabel={t('ui.search')} resetLabel={t('ui.reset')} resetHref="/profiles/passports">
		{#if data.all}<input type="hidden" name="all" value="1" />{/if}
		<DateRange range={data.range} />
	</FilterCard>
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	{#if data.cases.length === 0}<EmptyState title={t('prof.none')} icon={BookUser} />{/if}
	{#each data.cases as c (c.id)}
		<Card>
			<CardHeader icon={BookUser}>
				<CardTitle>{t('prof.pass.sent', { when: f.dateTime(c.createdAt) })}</CardTitle>
				{#snippet actions()}<Badge variant="warning">{t(c.document?.chipUnreadable ? 'prof.pass.chipUnread' : 'prof.pass.noChip')}</Badge><Badge variant={c.status === 'Open' ? 'warning' : c.status === 'Accepted' ? 'success' : 'outline'}>{t(`prof.pass.status.${c.status}`)}</Badge>{/snippet}
			</CardHeader>
			<CardContent class="grid gap-3">
				<Alert>{t(c.document?.chipUnreadable ? 'prof.pass.chipUnreadNote' : 'prof.pass.noChipNote')}</Alert>
				<div class="grid gap-4 lg:grid-cols-[auto_minmax(0,1fr)]">
					<div class="flex flex-wrap items-start gap-4">
						{#if c.document?.hasPagePicture}<PassportPagePicture documentId={c.documentId} />{/if}
						<ProfilePhotos travellerId={c.travellerId} photos={c.photos.filter((p) => p.kind === 'live')} />
					</div>
					<dl class="grid content-start gap-x-6 gap-y-2 text-sm sm:grid-cols-2">
						{#each [
							[t('prof.surname'), c.personal?.surname],
							[t('prof.givenNames'), c.personal?.givenNames],
							[t('prof.dateOfBirth'), c.personal?.dateOfBirth],
							[t('prof.nationality'), c.personal?.nationality],
							[t('prof.pass.number'), c.document?.number ?? c.document?.numberMasked],
							[t('prof.pass.issuer'), c.document?.issuingCountry],
							[t('prof.pass.expires'), c.document?.expiresOn]
						] as [label, value] (label)}
							<div><dt class="text-xs text-muted-foreground">{label}</dt><dd class="font-medium" dir="auto">{value ?? '-'}</dd></div>
						{/each}
						<div class="sm:col-span-2">
							<dt class="text-xs text-muted-foreground">{t('prof.pass.checks')}</dt>
							<dd class="mt-1 flex flex-wrap gap-1.5">
								{#each c.checks as k (k.kind)}
									<Badge variant={k.outcome === 'Passed' ? 'success' : k.outcome === 'Failed' ? 'destructive' : 'outline'}>{status(k.kind)}: {status(k.outcome)}{k.mismatches?.length ? ` (${k.mismatches.join(', ')})` : ''}</Badge>
								{/each}
							</dd>
						</div>
					</dl>
				</div>
				{#if c.status === 'Open'}
					<DecideForm id={c.id} noteLabel={t('prof.pass.note')} noteOptionalFor={['accept']} options={[['accept', t('prof.pass.accept')], ['newPicture', t('prof.pass.newPicture')], ['refuse', t('prof.pass.refuse')]]} />
				{:else if c.reviewedBy}
					<p class="text-sm text-muted-foreground">{t('prof.resolvedBy', { who: c.reviewedBy, note: c.note ?? '' })}</p>
				{/if}
			</CardContent>
		</Card>
	{/each}
</div>
