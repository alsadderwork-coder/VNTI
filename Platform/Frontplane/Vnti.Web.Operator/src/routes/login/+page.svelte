<script lang="ts">
	import Input from '@vnti/ui/input.svelte';
	import PasswordInput from '@vnti/ui/password-input.svelte';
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

<LoginShell brand={t('app.title')} tagline={t('login.tagline')} badge={t('app.subtitle')} testUsers={data.testUsers} testUsersTitle={t('login.testUsers')} testUsersHint={t('login.testUsersHint')}>
	{#snippet header()}
		{#each locales.filter((l) => l !== data.locale) as l (l)}
			<a class={buttonClass('ghost', 'sm')} href={`/locale?lang=${l}&next=${encodeURIComponent(page.url.pathname + page.url.search)}`} hreflang={l} lang={l} data-sveltekit-reload>{localeNames[l]}</a>
		{/each}
	{/snippet}
	<h1 class="text-3xl font-medium tracking-tight">{t('login.title')}</h1>
	<p class="mt-1 mb-4 text-sm text-muted-foreground">{t('login.lead')}</p>
	<form method="POST" class="grid gap-4">
		{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
		<Label>{t('common.email')}<Input name="email" type="email" required autocomplete="username" value={form?.email ?? ''} /></Label>
		<Label>{t('common.password')}<PasswordInput {t} name="password" required autocomplete="current-password" /></Label>
		<Button type="submit" size="lg" class="mt-2 w-full">{t('common.signIn')}</Button>
	</form>
</LoginShell>
