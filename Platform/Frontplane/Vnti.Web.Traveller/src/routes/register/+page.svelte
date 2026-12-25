<script lang="ts">
	import Input from '@vnti/ui/input.svelte';
	import PasswordInput from '@vnti/ui/password-input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import CountrySelect from '@vnti/ui/country-select.svelte';
	import { worldCountryOptions } from '@vnti/ui/countries';
	import { i18n } from '#lib/i18n.js';
	import { passwordRule } from '#lib/password.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, country } = $derived(i18n(data.locale));
	// ADR-063: only countries that are not members; a member's citizen registers with their own country.
	const nonMembers = $derived(worldCountryOptions(data.locale).filter((c) => !data.memberNationalities.includes(c.code)));
</script>

<h1 class="text-3xl font-medium tracking-tight">{t('register.title')}</h1>
<p class="mt-1.5 mb-3 text-sm text-pretty text-muted-foreground">{t('register.lead')}</p>
<!-- ADR-051 decision 1: this portal's country holds the profile. -->
{#if data.homeCountry}<p class="mb-4 text-sm text-pretty">{t('register.country', { country: country(data.homeCountry) })} <a class="font-medium text-primary underline-offset-4 hover:underline" href="/start">{t('register.chooseCountry')}</a></p>{/if}
<form method="POST" class="grid gap-4">
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if data.nationality}
		<input type="hidden" name="nationality" value={data.nationality} />
		<Label>{t('field.nationality')}<CountrySelect name="nationality-shown" value={data.nationality} options={worldCountryOptions(data.locale)} locked scopeLabel={t('register.nationalityFixed')} /></Label>
	{:else}
		<Label>{t('field.nationality')}<CountrySelect name="nationality" required value={form?.nationality ?? ''} options={nonMembers} scopeLabel={t('register.nonMemberNationality')} placeholder={t('country.search')} noResults={t('country.none')} /></Label>
	{/if}
	<Label>{t('field.name')}<Input name="displayName" autocomplete="name" value={form?.displayName ?? ''} /></Label>
	<Label>{t('field.email')}<Input name="email" type="email" required autocomplete="email" value={form?.email ?? ''} /></Label>
	<Label>{t('field.password')}<PasswordInput {t} name="password" required {...passwordRule(t)} autocomplete="new-password" /></Label>
	<Label>{t('register.passwordConfirm')}<PasswordInput {t} name="passwordConfirm" required {...passwordRule(t)} autocomplete="new-password" /></Label>
	<Button type="submit">{t('nav.register')}</Button>
</form>
