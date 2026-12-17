<script lang="ts">
	import { buttonClass } from '@vnti/ui/button.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';

	let { all }: { all: boolean } = $props();
	const { t } = $derived(i18n(page.data.locale));
</script>

<a class={buttonClass('outline')} href={`${page.url.pathname}?all=${all ? 0 : 1}`}>{all ? t('prof.openOnly') : t('prof.showDecided')}</a>
