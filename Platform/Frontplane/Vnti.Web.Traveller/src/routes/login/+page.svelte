<script lang="ts">
	import { CircleAlert, Lock, Mail } from '@lucide/svelte';
	import Input from '@vnti/ui/input.svelte';
	import PasswordInput from '@vnti/ui/password-input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import IconField from '#lib/ui/IconField.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, country } = $derived(i18n(data.locale));
	const register = $derived(form?.email ? `/register?email=${encodeURIComponent(form.email)}` : '/register');
	const unknown = $derived(form?.code === 'not-registered');
</script>

<h2 class="mb-4 text-3xl font-semibold tracking-tight max-lg:sr-only">{t('login.title')}</h2>
<form method="POST" class="grid gap-4">
	{#if data.verified}<Alert>{t('login.verified')}</Alert>{/if}
	{#if data.reset}<Alert>{t('reset.done')}</Alert>{/if}
	{#if form?.error && !unknown}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	<Label>{t('field.email')}<IconField icon={Mail}><Input name="email" type="email" required autocomplete="email" class={['ps-10', unknown && 'border-warning']} value={form?.email ?? data.email} /></IconField></Label>
	{#if unknown}
		<div role="alert" class="grid gap-3 rounded-xl border border-warning/50 bg-warning-subtle p-3 text-sm">
			<p class="flex gap-2.5"><CircleAlert class="mt-0.5 size-4 shrink-0 text-warning" aria-hidden="true" /><span><span class="block font-semibold">{t('login.notRegistered', { country: country(data.homeCountry) })}</span>{t('login.notRegisteredBody')}</span></p>
			<Button href={register} class="w-full">{t('nav.register')}</Button>
		</div>
	{/if}
	<Label>{t('field.password')}<IconField icon={Lock}><PasswordInput {t} name="password" required autocomplete="current-password" class="ps-10" /></IconField></Label>
	<div class="grid gap-1">
		<div class="flex flex-wrap items-center justify-between gap-x-4 gap-y-2 text-sm">
			<label class="flex items-center gap-2"><input type="checkbox" name="remember" checked={form?.remember ?? false} aria-describedby="remember-hint" class="size-4" />{t('login.remember')}</label>
			<a class="font-semibold text-primary hover:underline" href="/forgot-password">{t('reset.forgotLink')}</a>
		</div>
		<p id="remember-hint" class="text-xs text-muted-foreground">{t('login.rememberHint')}</p>
	</div>
	<Button type="submit" size="lg" variant={unknown ? 'outline' : 'default'} class="mt-1 w-full">{t('login.title')}</Button>
	{#if !unknown}
		<div class="flex items-center gap-3 text-xs text-muted-foreground before:h-px before:flex-1 before:bg-border after:h-px after:flex-1 after:bg-border">{t('login.or')}</div>
		<Button href={register} size="lg" variant="outline" class="w-full">{t('login.createAccount')}</Button>
	{/if}
</form>
