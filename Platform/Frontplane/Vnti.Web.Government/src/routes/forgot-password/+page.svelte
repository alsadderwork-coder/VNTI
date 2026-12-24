<script lang="ts">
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

<h1 class="text-3xl font-medium tracking-tight">{t('reset.forgotTitle')}</h1>
<p class="mt-1.5 mb-4 text-sm text-pretty text-muted-foreground">{t('reset.forgotLead')}</p>
<form method="POST" class="grid gap-4">
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	<Label>{t('common.email')}<Input name="email" type="email" required autocomplete="username" value={form?.email ?? page.url.searchParams.get('email') ?? ''} /></Label>
	<Button type="submit">{t('reset.send')}</Button>
	<a class="text-center text-sm text-primary hover:underline" href="/login">{t('reset.backToSignIn')}</a>
</form>
