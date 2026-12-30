<script lang="ts">
	import { Lock, Mail, UserRound } from '@lucide/svelte';
	import IconField from '#lib/ui/IconField.svelte';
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

	/** As the home service checks it: at least one letter, no digits. */
	const passportNamePattern = '(?=.*\\p{L})[^\\p{Nd}\\p{Cc}]*';
	let { data, form }: PageProps = $props();
	const { t } = $derived(i18n(data.locale));
	// ADR-063: only countries that are not members; a member's citizen registers with their own country.
	const nonMembers = $derived(worldCountryOptions(data.locale).filter((c) => !data.memberNationalities.includes(c.code)));
</script>

<form method="POST" class="grid gap-4">
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if data.nationality}
		<input type="hidden" name="nationality" value={data.nationality} />
		<Label>{t('field.nationality')}<CountrySelect name="nationality-shown" value={data.nationality} options={worldCountryOptions(data.locale)} locked scopeLabel={t('register.nationalityFixed')} /></Label>
	{:else}
		<Label>{t('field.nationality')}<CountrySelect name="nationality" required value={form?.nationality ?? ''} options={nonMembers} scopeLabel={t('register.nonMemberNationality')} placeholder={t('country.search')} noResults={t('country.none')} /></Label>
	{/if}
	<a class="-mt-2 w-fit text-sm font-semibold text-primary hover:underline" href="/start">{t('register.chooseCountry')}</a>
	<!-- ADR-096: asked once, here; the profile starts with it and the traveller can change it there. -->
	<Label>{t('field.passportName')}<IconField icon={UserRound}><Input name="displayName" required maxlength={200} pattern={passportNamePattern} title={t('register.nameLetters')} autocomplete="name" class="ps-10" value={form?.displayName ?? ''} /></IconField>
		<span class="text-xs font-normal text-muted-foreground">{t('field.passportNameHint')}</span>
	</Label>
	<Label>{t('field.email')}<IconField icon={Mail}><Input name="email" type="email" required autocomplete="email" class="ps-10" value={form?.email ?? data.email} /></IconField></Label>
	<Label>{t('field.password')}<IconField icon={Lock}><PasswordInput {t} name="password" required {...passwordRule(t)} autocomplete="new-password" class="ps-10" /></IconField></Label>
	<Label>{t('register.passwordConfirm')}<IconField icon={Lock}><PasswordInput {t} name="passwordConfirm" required {...passwordRule(t)} autocomplete="new-password" class="ps-10" /></IconField></Label>
	<p class="text-xs text-muted-foreground">{t('register.lead')}</p>
	<Button type="submit" size="lg" class="w-full">{t('nav.register')}</Button>
	<p class="text-center text-sm text-muted-foreground">{t('register.haveAccount')} <a class="font-semibold text-primary hover:underline" href="/login">{t('login.title')}</a></p>
</form>
