<!-- ADR-097: who the case is about: the two photos, the person, the passport and what the person said about themselves. -->
<script lang="ts">
	import Badge from '@vnti/ui/badge.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail } from '#lib/types.js';
	import { page } from '$app/state';
	import CasePhoto from '../CasePhoto.svelte';
	import Field from './Field.svelte';
	import More from './More.svelte';
	import { ageOn, twoLetter } from './logic.js';

	let { d, fileOf }: { d: CaseDetail; fileOf: (id: string) => string } = $props();
	const { t, f: fmt, country } = $derived(i18n(page.data.locale));
	const p = $derived(d.package);
	const a = $derived(p?.applicant);
	const contact = $derived(p?.contact);
	const photos = $derived((d.photos ?? []).filter((x) => x.kind !== 'trip'));
	const kind = (code: string) => {
		const text = t(`case.docType.${code}` as never);
		return text === `case.docType.${code}` ? code : text;
	};
</script>

<section id="applicant" aria-labelledby="applicant-name" class="min-w-0 scroll-mt-20 overflow-hidden rounded-xl border bg-card shadow-soft">
	<div class="flex flex-wrap items-center justify-between gap-x-4 gap-y-2 bg-brand-navy px-4 py-2.5 text-white dark:text-background">
		<h2 id="applicant-name" class="min-w-0 text-lg leading-tight font-semibold break-words"><bdi>{a ? `${a.givenNames} ${a.surname}` : d.summary.applicantName}</bdi></h2>
		{#if a?.verification}
			<!-- ADR-061 decisions 4 and 5: internal only; the traveller never sees this label. -->
			<div class="flex flex-wrap items-center gap-1.5" title={t('case.verification')}>
				<Badge variant={a.verification === 'verified' ? 'success' : 'warning'}>{t(`case.verification.${a.verification}`)}</Badge>
				{#if a.vettingBasis}<Badge class="md:whitespace-normal" variant="secondary">{t(`case.basis.${a.vettingBasis}` as never)}</Badge>{/if}
			</div>
		{/if}
	</div>
	<div class="flex flex-wrap items-start gap-x-5 gap-y-4 p-4">
		{#if photos.length}
			<div class="flex gap-3">
				{#each photos as x (x.id)}
					<figure class="grid w-28 content-start gap-1 text-center text-xs text-muted-foreground">
						<CasePhoto href={fileOf(x.id)} name={t(`case.photo.${x.kind}`)} fill />
						<figcaption>{t(`case.photo.${x.kind}`)}</figcaption>
					</figure>
				{/each}
			</div>
		{/if}
		{#if p && a}
			<div class="grid min-w-0 flex-[1_1_18rem] gap-3">
				<dl class="grid grid-cols-[repeat(auto-fill,minmax(min(100%,11rem),1fr))] gap-x-4 gap-y-3">
					<Field label={t('case.dateOfBirth')}>{t('case.birthAge', { date: fmt.date(a.dateOfBirth), age: ageOn(a.dateOfBirth) })}</Field>
					<Field label={t('apps.nationality')}>{country(twoLetter(a.nationality))}</Field>
					<Field label={kind(p.document.documentType)} note={country(twoLetter(p.document.issuingCountry))}><bdi dir="ltr" class="font-mono">{p.document.number}</bdi></Field>
					<Field label={t('case.validUntil')}>{fmt.date(p.document.expiresOn)}</Field>
					{#if contact}
						<Field label={t('case.phone')} note={t('case.selfDeclared')}><bdi dir="ltr">{contact.phone}</bdi></Field>
						<Field label={t('case.address')} note={[t('case.selfDeclared'), contact.cityNotListed ? t('case.cityTyped') : ''].filter(Boolean).join(', ')}><bdi>{[contact.addressLine1, contact.addressLine2, contact.city, contact.region, contact.postalCode, country(twoLetter(contact.country))].filter(Boolean).join(', ')}</bdi></Field>
					{:else if d.summary.kind === 'citizens'}
						<!-- ADR-097: applications sent before the home country received them. -->
						<Field label={t('case.phoneAddress')}>{t('case.notReceived')}</Field>
					{/if}
					{#each a.names ?? [] as n, i (i)}
						<Field label={t('case.nameIn', { script: n.script, purpose: n.purpose })} note={[n.transliterationScheme, t('case.selfDeclared')].filter(Boolean).join(', ')}><bdi>{n.givenNames} {n.surname}</bdi></Field>
					{/each}
					{#each p.supportingDocuments ?? [] as sd, i (i)}
						<Field label={`${kind(sd.documentType)}, ${country(twoLetter(sd.issuingCountry))}`} note={`${t('case.supportingDocument.note', { date: fmt.date(sd.expiresOn) })}, ${t('case.selfDeclared')}`}><bdi dir="ltr" class="font-mono">{sd.number}</bdi></Field>
					{/each}
					{#each a.confirmations ?? [] as c (c.country + c.confirmedAt)}
						<Field label={t('case.inPerson')}>{country(c.country)}, {fmt.date(c.confirmedAt)}</Field>
					{/each}
					{#if a.residence}<Field label={t('case.residenceShort')} note={t('case.residenceEnds')}>{country(a.residence.country)}, {fmt.date(a.residence.validUntil)}</Field>{/if}
				</dl>
				<More label={t('case.personId')}><p>{t('case.applicant.description', { subject: p.subjectId })}</p></More>
			</div>
		{/if}
	</div>
</section>
