<script lang="ts">
	import Badge from '@vnti/ui/badge.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail } from '#lib/types.js';
	import { page } from '$app/state';
	import CasePhoto from '../CasePhoto.svelte';
	import Field from './Field.svelte';
	import More from './More.svelte';
	import { ageOn, twoLetter } from './logic.js';

	let { d, fileOf, class: className }: { d: CaseDetail; fileOf: (id: string) => string; class?: string } = $props();
	const { t, f: fmt, status, country } = $derived(i18n(page.data.locale));
	const a = $derived(d.package?.applicant);
	const contact = $derived(d.package?.contact);
	const photos = $derived((d.photos ?? []).filter((p) => p.kind !== 'trip'));
	const face = $derived(d.package?.evidence.find((e) => e.kind === 'FaceMatch'));
	const live = $derived(d.package?.evidence.find((e) => e.kind === 'Liveness'));
	const variant = (outcome: string) => (outcome === 'Passed' ? 'success' : outcome === 'Failed' ? 'destructive' : 'warning');
</script>

<section id="applicant" aria-labelledby="applicant-name" class={['flex min-w-0 scroll-mt-20 flex-col overflow-hidden rounded-xl border bg-card shadow-soft', className]}>
	<div class="bg-brand-navy px-4 py-3 text-white dark:text-background">
		<div class="text-xs opacity-80">{t('case.applicant')}</div>
		<h2 id="applicant-name" class="text-lg leading-tight font-semibold break-words"><bdi>{a ? `${a.givenNames} ${a.surname}` : d.summary.applicantName}</bdi></h2>
	</div>
	<div class="grid gap-4 p-4">
		{#if photos.length}
			<div class="grid grid-cols-2 gap-3">
				{#each photos as p (p.id)}
					<figure class="grid min-w-0 gap-1 text-center text-xs text-muted-foreground">
						<CasePhoto href={fileOf(p.id)} name={t(`case.photo.${p.kind}`)} fill />
						<figcaption>{t(`case.photo.${p.kind}`)}</figcaption>
					</figure>
				{/each}
			</div>
		{/if}
		{#if face || live}
			<div class="grid grid-cols-2 gap-3 text-sm">
				{#if face}<div class="flex flex-wrap items-center justify-between gap-1 rounded-lg bg-muted px-2.5 py-2"><span class="font-medium">{t('case.samePerson')}</span><Badge variant={variant(face.outcome)}>{status(face.outcome)}{face.confidence !== null ? ` ${face.confidence.toFixed(2)}` : ''}</Badge></div>{/if}
				{#if live}<div class="flex flex-wrap items-center justify-between gap-1 rounded-lg bg-muted px-2.5 py-2"><span class="font-medium">{t('case.livePerson')}</span><Badge variant={variant(live.outcome)}>{status(live.outcome)}</Badge></div>{/if}
			</div>
		{/if}
		{#if a}
			<dl class="grid grid-cols-2 gap-3">
				<Field label={t('case.dateOfBirth')}>{t('case.birthAge', { date: fmt.date(a.dateOfBirth), age: ageOn(a.dateOfBirth) })}</Field>
				<Field label={t('apps.nationality')}>{country(twoLetter(a.nationality))}</Field>
				{#if contact}
					<Field label={t('case.phone')} note={t('case.selfDeclared')}><bdi dir="ltr">{contact.phone}</bdi></Field>
					<Field label={t('case.address')} note={t('case.selfDeclared')}><bdi>{[contact.addressLine1, contact.addressLine2, contact.city, contact.region, contact.postalCode, country(twoLetter(contact.country))].filter(Boolean).join(', ')}</bdi></Field>
				{/if}
				{#each a.names ?? [] as n, i (i)}
					<Field label={t('case.nameIn', { script: n.script, purpose: n.purpose })} note={[n.transliterationScheme, t('case.selfDeclared')].filter(Boolean).join(', ')}><bdi>{n.givenNames} {n.surname}</bdi></Field>
				{/each}
				{#each a.confirmations ?? [] as c (c.country + c.confirmedAt)}
					<Field label={t('case.inPerson')}>{country(c.country)}, {fmt.date(c.confirmedAt)}</Field>
				{/each}
				{#if a.residence}<Field label={t('case.residenceShort')} note={t('case.residenceEnds')}>{country(a.residence.country)}, {fmt.date(a.residence.validUntil)}</Field>{/if}
			</dl>
			{#if a.verification}
				<!-- ADR-061 decisions 4 and 5: internal only; the traveller never sees this label. -->
				<div class="flex flex-wrap items-center gap-1.5" title={t('case.verification')}>
					<Badge variant={a.verification === 'verified' ? 'success' : 'warning'}>{t(`case.verification.${a.verification}`)}</Badge>
					{#if a.vettingBasis}<Badge class="md:whitespace-normal" variant="secondary">{t(`case.basis.${a.vettingBasis}` as never)}</Badge>{/if}
				</div>
			{/if}
			<More label={t('case.personId')}><p>{t('case.applicant.description', { subject: d.package?.subjectId ?? '' })}</p></More>
		{/if}
	</div>
</section>
