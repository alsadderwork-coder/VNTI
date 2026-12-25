<script lang="ts">
	import Input from '@vnti/ui/input.svelte';
	import PasswordInput from '@vnti/ui/password-input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t } = $derived(i18n(data.locale));
</script>

<h1 class="text-3xl font-medium tracking-tight">{t('login.title')}</h1>
<p class="mt-1.5 mb-4 text-sm text-pretty text-muted-foreground">{t('login.lead')}</p>
<form method="POST" class="grid gap-4">
	{#if data.verified}<Alert>{t('login.verified')}</Alert>{/if}
	{#if data.reset}<Alert>{t('reset.done')}</Alert>{/if}
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	<Label>{t('field.email')}<Input name="email" type="email" required autocomplete="email" value={form?.email ?? data.email} /></Label>
	<Label>{t('field.password')}<PasswordInput {t} name="password" required autocomplete="current-password" /></Label>
	<Button type="submit" size="lg" class="mt-2 w-full">{t('login.title')}</Button>
	<div class="flex flex-wrap justify-center gap-x-4 gap-y-1 text-sm">
		<a class="text-primary hover:underline" href="/forgot-password">{t('reset.forgotLink')}</a>
		<a class="text-primary hover:underline" href="/start">{t('login.noAccount')}</a>
	</div>
</form>
