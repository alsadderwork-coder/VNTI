<!--
	ADR-063 (walkthrough item 15): phone number as a country calling code drop-down plus the national number, checked
	for the chosen country with libphonenumber-js. Posts the number in E.164 form (+18765550100) under `name`; the
	server action checks it again.
-->
<script lang="ts">
	import { getCountries, getCountryCallingCode, parsePhoneNumberFromString, type CountryCode } from 'libphonenumber-js/min';
	import Select from '@vnti/ui/select.svelte';
	import Input from '@vnti/ui/input.svelte';

	let {
		name,
		value = '',
		defaultCountry,
		required = false,
		locale = 'en',
		codeLabel,
		numberLabel,
		invalidText
	}: {
		name: string;
		value?: string;
		/** alpha-2, used when there is no stored number yet. */
		defaultCountry?: string;
		required?: boolean;
		locale?: string;
		codeLabel: string;
		numberLabel: string;
		invalidText: (country: string) => string;
	} = $props();

	const names = $derived(new Intl.DisplayNames([locale], { type: 'region' }));
	const countries = $derived(
		getCountries()
			.map((c) => ({ code: c, label: `${names.of(c) ?? c} (+${getCountryCallingCode(c)})` }))
			.sort((a, b) => a.label.localeCompare(b.label, locale))
	);

	// svelte-ignore state_referenced_locally
	let country = $state<string>((value ? parsePhoneNumberFromString(value)?.country : undefined) ?? defaultCountry ?? 'JM');
	// svelte-ignore state_referenced_locally
	let national = $state<string>(value ? (parsePhoneNumberFromString(value)?.formatNational() ?? value) : '');
	const parsed = $derived(national.trim() ? parsePhoneNumberFromString(national, country as CountryCode) : undefined);
	const valid = $derived(!national.trim() || (parsed?.isValid() ?? false));
	const e164 = $derived(parsed?.isValid() ? parsed.number : national.trim() ? national.trim() : '');
</script>

<div class="grid gap-3 sm:grid-cols-[minmax(0,14rem)_minmax(0,1fr)]">
	<label class="flex min-w-0 flex-col gap-1.5 text-sm font-medium">
		{codeLabel}
		<Select bind:value={country} autocomplete="tel-country-code">
			{#each countries as c (c.code)}<option value={c.code}>{c.label}</option>{/each}
		</Select>
	</label>
	<label class="flex min-w-0 flex-col gap-1.5 text-sm font-medium">
		{numberLabel}
		<input type="hidden" {name} value={e164} />
		<Input bind:value={national} type="tel" inputmode="tel" autocomplete="tel-national" dir="ltr" maxlength={20} {required} aria-invalid={!valid} />
		{#if !valid}<span class="text-xs font-normal text-destructive">{invalidText(names.of(country) ?? country)}</span>{/if}
	</label>
</div>
