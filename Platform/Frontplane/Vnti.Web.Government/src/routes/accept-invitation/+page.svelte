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
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { form }: PageProps = $props();
	const { t } = $derived(i18n(page.data.locale));
</script>

<Card class="mx-auto max-w-md">
	<CardHeader>
		<CardTitle>{t('invite.title')}</CardTitle>
		<CardDescription>{t('invite.description')}</CardDescription>
	</CardHeader>
	<CardContent>
		<form method="POST" class="grid gap-4">
			{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
			<Label>{t('common.email')}<Input name="email" type="email" required autocomplete="username" value={form?.email ?? ''} /></Label>
			<Label>{t('invite.code')}<Input name="code" required autocomplete="one-time-code" class="font-mono uppercase" /></Label>
			<Label>{t('invite.newPassword')}<Input name="password" type="password" required minlength={15} autocomplete="new-password" /></Label>
			<Label>{t('invite.repeat')}<Input name="confirm" type="password" required minlength={15} autocomplete="new-password" /></Label>
			<Button type="submit">{t('invite.submit')}</Button>
		</form>
	</CardContent>
</Card>
