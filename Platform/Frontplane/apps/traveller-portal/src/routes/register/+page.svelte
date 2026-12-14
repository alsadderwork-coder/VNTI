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
	const { t } = $derived(i18n(data.locale));
</script>

<Card class="mx-auto max-w-md">
	<CardHeader>
		<CardTitle>{t('register.title')}</CardTitle>
		<CardDescription>{t('register.lead')}</CardDescription>
	</CardHeader>
	<CardContent>
		<form method="POST" class="grid gap-4">
			{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
			<Label>{t('field.name')}<Input name="displayName" autocomplete="name" /></Label>
			<Label>{t('field.email')}<Input name="email" type="email" required autocomplete="email" value={form?.email ?? ''} /></Label>
			<Label>{t('field.password')}<Input name="password" type="password" required minlength={15} autocomplete="new-password" /></Label>
			<Button type="submit">{t('nav.register')}</Button>
		</form>
	</CardContent>
</Card>
