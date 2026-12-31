<script lang="ts">
	import { untrack } from 'svelte';
	import { BookUser, UserRound } from '@lucide/svelte';
	import Table from '@vnti/ui/table.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Select from '@vnti/ui/select.svelte';
	import DatePicker from '@vnti/ui/date-picker.svelte';
	import CountrySelect from '@vnti/ui/country-select.svelte';
	import { worldCountryOptions } from '@vnti/ui/countries';
	import { statusVariant } from '#lib/index.js';
	import { i18n } from '#lib/i18n.js';
	import type { Locale } from '@vnti/ui/i18n';
	import type { DocumentTypeView, ProfileView } from '#lib/types.js';

	/** ADR-063: shared by the profile page and the guided application (walkthrough items 15 and 18). */
	type Data = { profile: ProfileView; locale: Locale; homeCountry: string; homeNationality: string; otherMemberNationalities: string[]; documentTypes: DocumentTypeView[] };
	// Ahmad 22 December 2026: embedded, the fields belong to the caller's form and its one Save button.
	let { data, form, action = '', embedded = false }: { data: Data; form?: { section?: string; error?: string; saved?: boolean } | null; action?: string; embedded?: boolean } = $props();
	const profile = $derived(data.profile);
	const { t, f } = $derived(i18n(data.locale));
	const scopeWorld = $derived(t('country.scope.world'));
	const world = $derived(worldCountryOptions(data.locale));
	const today = new Date().toISOString().slice(0, 10);
	// A member's citizen holds the profile with their own country, so other members' nationalities are not offered.
	const nationalityOptions = $derived(world.filter((c) => !data.otherMemberNationalities.includes(c.code)));
	const lockedNationality = $derived(profile.registeredNationality ?? null);
	let nationality = $state(untrack(() => data.profile.registeredNationality ?? data.profile.personal?.nationality ?? ''));
	// Verified details change only through a new verification, so the permit is not asked again.
	const verified = $derived(!['Incomplete', 'CorrectionRequired', 'IdentityPending'].includes(profile.status));
	const nonMember = $derived(!!nationality && nationality !== data.homeNationality);
	// ADR-061: a resident of this country declares the permit; the register is checked when the details are saved.
	let resident = $state(untrack(() => data.profile.vettingBasis === 'resident'));
</script>

<Card>
	<CardHeader icon={UserRound}>
		<CardTitle>{t('profile.personal.title')}</CardTitle>
		<CardDescription>{t('profile.personal.lead')}</CardDescription>
	</CardHeader>
	<CardContent>
		<svelte:element this={embedded ? 'div' : 'form'} method={embedded ? undefined : 'POST'} action={embedded ? undefined : `${action}?/personal`} class="grid gap-4 sm:grid-cols-2">
			{#if form?.section === 'personal' && form.error}<Alert variant="destructive" formError class="sm:col-span-2">{form.error}</Alert>{/if}
			{#if form?.section === 'personal' && form.saved}<Alert class="sm:col-span-2">{t('profile.saved')}</Alert>{/if}
			<!-- ADR-083 (Ahmad 29 December 2026): one field; the officers keep surname and given names apart. -->
			<Label class="sm:col-span-2">{t('field.passportName')}<Input name="fullName" required maxlength={200} autocomplete="name" value={profile.personal?.fullName ?? profile.registeredName ?? ''} />
				<span class="text-xs font-normal text-muted-foreground">{t('field.passportNameHint')}</span>
			</Label>
			<Label>{t('field.dateOfBirth')}<DatePicker name="dateOfBirth" required min="1900-01-01" max={today} locale={data.locale} placeholder={t('date.choose')} value={profile.personal?.dateOfBirth ?? ''} /></Label>
			<Label>{t('field.nationality')}
				<CountrySelect name="nationality" required bind:value={nationality} options={nationalityOptions} locked={!!lockedNationality} scopeLabel={lockedNationality ? t('profile.personal.nationalityLocked') : scopeWorld} placeholder={t('country.search')} noResults={t('country.none')} />
			</Label>
			{#if nonMember && !verified}
				<!-- ADR-063: no visit question. A resident declares the permit; anyone else is partially verified until a border confirms them in person (ADR-061). -->
				<div class="grid gap-2 text-sm sm:col-span-2">
					<label class="flex items-start gap-2"><input type="checkbox" name="resident" bind:checked={resident} class="mt-0.5" /><span>{t('profile.personal.residentCheck', { country: data.homeCountry || '?' })}</span></label>
					{#if resident}
						<Label class="ms-6 max-w-sm">{t('profile.personal.permitNumber')}<Input name="residencePermitNumber" required minlength={4} maxlength={30} autocomplete="off" /></Label>
						<p class="ms-6 text-xs text-muted-foreground">{t('profile.personal.permitHint', { country: data.homeCountry || '?' })}</p>
					{:else}
						<p class="ms-6 text-xs text-muted-foreground">{t('profile.personal.notResidentHint', { country: data.homeCountry || '?' })}</p>
					{/if}
				</div>
			{/if}
			{#if profile.residence}
				<Alert class="sm:col-span-2" title={t('profile.personal.residenceTitle')}>{t('profile.personal.residenceBody', { number: profile.residence.permitNumberMasked, date: f.date(profile.residence.validUntil) })}</Alert>
			{/if}
			{#if !embedded}<div class="sm:col-span-2"><Button type="submit">{t('profile.personal.save')}</Button></div>{/if}
		</svelte:element>
	</CardContent>
</Card>