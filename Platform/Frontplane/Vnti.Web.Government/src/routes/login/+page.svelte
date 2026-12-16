<script lang="ts">
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import LoginShell from '@vnti/ui/login-shell.svelte';
	import { localeNames, locales } from '@vnti/ui/i18n';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t } = $derived(i18n(data.locale));
</script>

<LoginShell
	brand={(data.locale === 'ar' ? data.branding?.titleAr : data.branding?.title) || t('login.brand')}
	tagline={(data.locale === 'ar' ? data.branding?.sloganAr : data.branding?.slogan) || t('login.tagline')}
	badge={t('app.destination', { country: data.country })}
	testUsers={data.testUsers}
	testUsersTitle={t('login.testUsers')}
	testUsersHint={t('login.testUsersHint')}>
	{#snippet header()}
		<a class={buttonClass('ghost', 'sm')} href="/potential-countries">{t('pc.menu')}</a>
		{#each locales.filter((l) => l !== data.locale) as l (l)}
			<a class={buttonClass('ghost', 'sm')} href={`/locale?lang=${l}&next=${encodeURIComponent(page.url.pathname + page.url.search)}`} hreflang={l} lang={l} data-sveltekit-reload>{localeNames[l]}</a>
		{/each}
	{/snippet}
	<h2 class="text-2xl font-semibold tracking-tight">{t('login.title')}</h2>
	<p class="mt-1 mb-6 text-sm text-muted-foreground">{t('login.lead')}</p>
	<form method="POST" class="grid gap-4">
		{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
		{#if page.url.searchParams.get('accepted')}<Alert>{t('login.accepted')}</Alert>{/if}
		<Label>{t('common.email')}<Input name="email" type="email" required autocomplete="username" value={form?.email ?? ''} class="h-11 rounded-xl bg-white/70" /></Label>
		<Label>{t('common.password')}<Input name="password" type="password" required autocomplete="current-password" class="h-11 rounded-xl bg-white/70" /></Label>
		<Button type="submit" class="mt-2 h-11 w-full rounded-xl shadow-lg shadow-primary/30">{t('common.signIn')}</Button>
		<a class="text-center text-sm text-primary hover:underline" href="/accept-invitation">{t('login.haveCode')}</a>
	</form>
</LoginShell>
