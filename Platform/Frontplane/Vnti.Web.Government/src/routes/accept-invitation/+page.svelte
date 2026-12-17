<script lang="ts">
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Select from '@vnti/ui/select.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { form }: PageProps = $props();
	const { t } = $derived(i18n(page.data.locale));
</script>

<h1 class="text-3xl font-medium tracking-tight">{t('invite.title')}</h1>
<p class="mt-1.5 mb-6 text-sm text-pretty text-muted-foreground">{t('invite.description')}</p>
<form method="POST" class="grid gap-4">
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	<Label>{t('common.email')}<Input name="email" type="email" required autocomplete="username" value={form?.email ?? ''} /></Label>
	<Label>{t('invite.for')}<Select name="kind"><option value="cases">{t('invite.for.cases')}</option><option value="profiles">{t('invite.for.profiles')}</option></Select></Label>
	<Label>{t('invite.code')}<Input name="code" required autocomplete="one-time-code" class="font-mono uppercase" /></Label>
	<Label>{t('invite.newPassword')}<Input name="password" type="password" required minlength={15} autocomplete="new-password" /></Label>
	<Label>{t('invite.repeat')}<Input name="confirm" type="password" required minlength={15} autocomplete="new-password" /></Label>
	<Button type="submit">{t('invite.submit')}</Button>
</form>
