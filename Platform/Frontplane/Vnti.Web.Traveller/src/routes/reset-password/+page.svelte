<script lang="ts">
	import Input from '@vnti/ui/input.svelte';
	import PasswordInput from '@vnti/ui/password-input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { i18n } from '#lib/i18n.js';
	import { passwordRule } from '#lib/password.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t } = $derived(i18n(data.locale));
	const email = $derived(form?.email ?? data.email);
</script>

<h1 class="text-3xl font-medium tracking-tight">{t('reset.title')}</h1>
<p class="mt-1.5 mb-4 text-sm text-pretty text-muted-foreground">{t('reset.lead')}</p>
<form method="POST" class="grid gap-4">
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if data.sent && !form}<Alert>{t('reset.sent')}</Alert>{/if}
	<Label>{t('field.email')}<Input name="email" type="email" required autocomplete="username" value={email} /></Label>
	<Label>{t('reset.code')}<Input name="code" required maxlength={8} autocomplete="one-time-code" class="font-mono uppercase" /></Label>
	<Label>{t('reset.newPassword')}<PasswordInput {t} name="password" required {...passwordRule(t)} autocomplete="new-password" /></Label>
	<Label>{t('reset.repeat')}<PasswordInput {t} name="confirm" required {...passwordRule(t)} autocomplete="new-password" /></Label>
	<Button type="submit">{t('reset.submit')}</Button>
	<a class="text-center text-sm text-primary hover:underline" href={`/forgot-password?email=${encodeURIComponent(email)}`}>{t('reset.again')}</a>
</form>
