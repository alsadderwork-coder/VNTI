<script lang="ts">
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const email = $derived(form?.email ?? data.email);
	const { t } = $derived(i18n(data.locale));
</script>

<h1 class="text-3xl font-medium tracking-tight">{t('verify.title')}</h1>
<p class="mt-1.5 mb-4 text-sm text-pretty text-muted-foreground">{t('verify.lead')}</p>
<form method="POST" action="?/verify" class="grid gap-4">
	{#if form && 'error' in form && form.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if form && 'resent' in form}<Alert>{t('verify.resent')}</Alert>{/if}
	<Label>{t('field.email')}<Input name="email" type="email" required value={email} /></Label>
	<Label>{t('field.code')}<Input name="code" inputmode="numeric" required maxlength={6} autocomplete="one-time-code" /></Label>
	<div class="flex flex-col gap-2 sm:flex-row">
		<Button type="submit">{t('verify.confirm')}</Button>
		<Button type="submit" variant="outline" formaction="?/resend" formnovalidate>{t('verify.resend')}</Button>
	</div>
</form>
