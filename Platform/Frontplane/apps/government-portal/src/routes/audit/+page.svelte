<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
</script>

<div class="grid gap-6">
	<h1 class="text-2xl font-semibold">Audit</h1>
	<Card>
		<CardHeader><CardTitle>Chain verification</CardTitle><CardDescription>Recomputes the hash chain of this destination's audit log.</CardDescription></CardHeader>
		<CardContent><pre class="overflow-x-auto text-xs">{JSON.stringify(data.verify, null, 2)}</pre></CardContent>
	</Card>
	<Card>
		<CardHeader><CardTitle>Chain head</CardTitle><CardDescription>Record this value elsewhere to detect truncation later.</CardDescription></CardHeader>
		<CardContent><pre class="overflow-x-auto text-xs">{JSON.stringify(data.head, null, 2)}</pre></CardContent>
	</Card>
</div>
