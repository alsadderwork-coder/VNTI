<!--
	Address and phone (ADR-051 decision 6), inside the caller's form: the profile page, the guided application (a home
	country always receives them, ADR-097) and the order of a printed card. With `required` the ones a parcel needs are
	required. ADR-098: the country first, then its city, then the address.
-->
<script lang="ts">
	import { untrack } from 'svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import CountrySelect from '@vnti/ui/country-select.svelte';
	import { alpha2Of, worldCountryOptions } from '@vnti/ui/countries';
	import CityField from '#lib/profile/CityField.svelte';
	import PhoneField from '#lib/profile/PhoneField.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { Locale } from '@vnti/ui/i18n';
	import type { Cities, ContactDetails } from '#lib/types.js';

	let {
		contact,
		cities,
		had = false,
		locale,
		nationality,
		homeNationality,
		required = false
	}: { contact: Partial<ContactDetails> | null | undefined; cities: Cities; had?: boolean; locale: Locale; nationality?: string | null; homeNationality?: string | null; required?: boolean } = $props();
	const { t } = $derived(i18n(locale));
	const world = $derived(worldCountryOptions(locale));
	let country = $state(untrack(() => contact?.country ?? ''));
</script>

<input type="hidden" name="contactHad" value={had ? '1' : ''} />
<Label>{t('profile.contact.country')}<CountrySelect name="country" {required} bind:value={country} options={world} placeholder={t('country.search')} noResults={t('country.none')} /></Label>
<CityField {country} {cities} {contact} {locale} {required} />
<Label class="sm:col-span-2">{t('profile.contact.line1')}<Input name="addressLine1" {required} maxlength={120} autocomplete="address-line1" value={contact?.addressLine1 ?? ''} /></Label>
<Label class="sm:col-span-2">{t('profile.contact.line2')}<Input name="addressLine2" maxlength={120} autocomplete="address-line2" value={contact?.addressLine2 ?? ''} /></Label>
<Label>{t('profile.contact.region')}<Input name="region" maxlength={80} autocomplete="address-level1" value={contact?.region ?? ''} /></Label>
<Label>{t('profile.contact.postalCode')}<Input name="postalCode" maxlength={20} dir="ltr" autocomplete="postal-code" value={contact?.postalCode ?? ''} /></Label>
<div class="sm:col-span-2">
	<PhoneField name="phone" {required} value={contact?.phone ?? ''} defaultCountry={alpha2Of(contact?.country || nationality || '') ?? alpha2Of(homeNationality ?? '')} {locale} codeLabel={t('phone.code')} numberLabel={t('phone.number')} invalidText={(country) => t('phone.invalid', { country })} />
</div>
