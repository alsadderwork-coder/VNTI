<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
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

<Card class="mx-auto max-w-md">
	<CardHeader>
		<CardTitle>{t('verify.title')}</CardTitle>
		<CardDescription>{t('verify.lead')}</CardDescription>
	</CardHeader>
	<CardContent>
		<form method="POST" action="?/verify" class="grid gap-4">
			{#if form && 'error' in form && form.error}<Alert variant="destructive">{form.error}</Alert>{/if}
			{#if form && 'resent' in form}<Alert>{t('verify.resent')}</Alert>{/if}
			<Label>{t('field.email')}<Input name="email" type="email" required value={email} /></Label>
			<Label>{t('field.code')}<Input name="code" inputmode="numeric" required maxlength={6} autocomplete="one-time-code" /></Label>
			<div class="flex gap-2">
				<Button type="submit">{t('verify.confirm')}</Button>
				<Button type="submit" variant="outline" formaction="?/resend" formnovalidate>{t('verify.resend')}</Button>
			</div>
		</form>
	</CardContent>
</Card>
