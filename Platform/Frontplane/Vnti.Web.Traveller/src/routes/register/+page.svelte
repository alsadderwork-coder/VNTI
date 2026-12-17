<script lang="ts">
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, country } = $derived(i18n(data.locale));
</script>

<h1 class="text-3xl font-medium tracking-tight">{t('register.title')}</h1>
<p class="mt-1.5 mb-3 text-sm text-pretty text-muted-foreground">{t('register.lead')}</p>
<!-- ADR-051 decision 1: this portal's country holds the profile. -->
{#if data.homeCountry}<p class="mb-6 text-sm text-pretty">{t('register.country', { country: country(data.homeCountry) })} <a class="font-medium text-primary underline-offset-4 hover:underline" href="/start">{t('register.chooseCountry')}</a></p>{/if}
<form method="POST" class="grid gap-4">
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	<Label>{t('field.name')}<Input name="displayName" autocomplete="name" /></Label>
	<Label>{t('field.email')}<Input name="email" type="email" required autocomplete="email" value={form?.email ?? ''} /></Label>
	<Label>{t('field.password')}<Input name="password" type="password" required minlength={15} autocomplete="new-password" /></Label>
	<Button type="submit">{t('nav.register')}</Button>
</form>
