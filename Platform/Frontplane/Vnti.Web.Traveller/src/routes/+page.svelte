<script lang="ts">
	import Button from '@vnti/ui/button.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t } = $derived(i18n(data.locale));
</script>

<section class="grid gap-6 py-10">
	<h1 class="text-3xl font-semibold tracking-tight">{t('home.title')}</h1>
	<p class="max-w-2xl text-muted-foreground">{t('home.lead')}</p>
	<div class="flex gap-2">
		<Button href="/register" size="lg">{t('nav.register')}</Button>
		<Button href="/login" variant="outline" size="lg">{t('nav.signIn')}</Button>
	</div>
</section>
