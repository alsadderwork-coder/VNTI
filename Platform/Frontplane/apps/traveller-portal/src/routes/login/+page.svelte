<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
</script>

<Card class="mx-auto max-w-md">
	<CardHeader><CardTitle>Sign in</CardTitle></CardHeader>
	<CardContent>
		<form method="POST" class="grid gap-4">
			{#if data.verified}<Alert>Email confirmed. You can sign in now.</Alert>{/if}
			{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
			<Label>Email<Input name="email" type="email" required autocomplete="email" value={form?.email ?? data.email} /></Label>
			<Label>Password<Input name="password" type="password" required autocomplete="current-password" /></Label>
			<Button type="submit">Sign in</Button>
		</form>
	</CardContent>
</Card>
