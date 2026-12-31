<!--
	ADR-098 (Ahmad 31 December 2026): the city of an address. A member country keeps a list of its cities, which ends with
	"not in the list"; for any other country the city is typed. Closed until a country is chosen.
-->
<script lang="ts">
	import { untrack } from 'svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import CountrySelect from '@vnti/ui/country-select.svelte';
	import { pick } from '@vnti/ui/content-languages';
	import { i18n } from '#lib/i18n.js';
	import type { Locale } from '@vnti/ui/i18n';
	import type { Cities, ContactDetails } from '#lib/types.js';

	let { country, cities, contact, locale, required = false }: { country: string; cities: Cities; contact: Partial<ContactDetails> | null | undefined; locale: Locale; required?: boolean } = $props();
	const { t } = $derived(i18n(locale));
	const other = '*';
	const list = $derived(cities[country] ?? []);

	function saved(): { code: string; typed: string } {
		const city = contact?.city ?? '';
		const own = contact?.country ? (cities[contact.country] ?? []) : [];
		if (!own.length || !city) return { code: '', typed: city };
		const known = own.find((c) => c.code === contact?.cityCode) ?? own.find((c) => Object.values(c.name).some((n) => n.toLowerCase() === city.toLowerCase()));
		return known ? { code: known.code, typed: '' } : { code: other, typed: city };
	}
	const start = untrack(saved);
	let code = $state(start.code);
	let typed = $state(start.typed);
	// Another country has other cities.
	let last = untrack(() => country);
	$effect(() => {
		if (country === last) return;
		last = country;
		code = '';
		typed = '';
	});
	const chosen = $derived(list.find((c) => c.code === code));
</script>

{#if !country}
	<Label>{t('profile.contact.city')}<Input disabled placeholder={t('profile.contact.countryFirst')} /></Label>
{:else if list.length}
	<div class="grid content-start gap-3">
		<Label>{t('profile.contact.city')}
			{#key country}<CountrySelect name="cityCode" {required} bind:value={code} options={list.map((c) => ({ code: c.code, label: pick(c.name, locale) ?? c.code }))} showCode={false} extra={{ code: other, label: t('profile.contact.cityOther') }} placeholder={t('profile.contact.citySearch')} noResults={t('profile.contact.cityOther')} />{/key}
		</Label>
		{#if code === other}
			<input type="hidden" name="cityNotListed" value="1" />
			<Label>{t('profile.contact.cityType')}<Input name="city" {required} maxlength={80} bind:value={typed} /></Label>
		{:else}
			<input type="hidden" name="city" value={chosen ? (pick(chosen.name, 'en') ?? '') : ''} />
		{/if}
	</div>
{:else}
	<Label>{t('profile.contact.city')}<Input name="city" {required} maxlength={80} autocomplete="address-level2" bind:value={typed} /></Label>
{/if}
