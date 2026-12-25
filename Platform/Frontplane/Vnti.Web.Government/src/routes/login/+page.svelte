<script lang="ts">
	import Input from '@vnti/ui/input.svelte';
	import PasswordInput from '@vnti/ui/password-input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import DestinationMap from '@vnti/ui/destination-map.svelte';
	import LoginShell from '@vnti/ui/login-shell.svelte';
	import { localeNames, locales } from '@vnti/ui/i18n';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, country } = $derived(i18n(data.locale));
</script>

<LoginShell
	brand={(data.locale === 'ar' ? data.branding?.titleAr : data.branding?.title) || t('login.brand')}
	tagline={(data.locale === 'ar' ? data.branding?.sloganAr : data.branding?.slogan) || t('login.tagline')}
	badge={t('app.destination', { country: country(data.country) })}
	testUsers={data.testUsers}
	testUsersTitle={t('login.testUsers')}
	testUsersHint={t('login.testUsersHint')}>
	{#snippet art()}<DestinationMap countries={[{ code: data.country, name: country(data.country) }]} />{/snippet}
	{#snippet header()}
		<a class={buttonClass('ghost', 'sm')} href="/potential-countries">{t('pc.menu')}</a>
		{#each locales.filter((l) => l !== data.locale) as l (l)}
			<a class={buttonClass('ghost', 'sm')} href={`/locale?lang=${l}&next=${encodeURIComponent(page.url.pathname + page.url.search)}`} hreflang={l} lang={l} data-sveltekit-reload>{localeNames[l]}</a>
		{/each}
	{/snippet}
	<h1 class="text-3xl font-medium tracking-tight">{t('login.title')}</h1>
	<p class="mt-1 mb-4 text-sm text-muted-foreground">{t('login.lead')}</p>
	<form method="POST" class="grid gap-4">
		{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
		{#if page.url.searchParams.get('accepted')}<Alert>{t('login.accepted')}</Alert>{/if}
		{#if page.url.searchParams.get('reset')}<Alert>{t('reset.done')}</Alert>{/if}
		<Label>{t('common.email')}<Input name="email" type="email" required autocomplete="username" value={form?.email ?? ''} /></Label>
		<Label>{t('common.password')}<PasswordInput {t} name="password" required autocomplete="current-password" /></Label>
		<Button type="submit" size="lg" class="mt-2 w-full">{t('common.signIn')}</Button>
		<div class="flex flex-wrap justify-center gap-x-4 gap-y-1 text-sm">
			<a class="text-primary hover:underline" href="/forgot-password">{t('reset.forgotLink')}</a>
			<a class="text-primary hover:underline" href="/accept-invitation">{t('login.haveCode')}</a>
		</div>
	</form>
</LoginShell>
