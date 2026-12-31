<script lang="ts">
	import CaseQueue from '#lib/cases/CaseQueue.svelte';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
</script>

<CaseQueue {data} {form} />
