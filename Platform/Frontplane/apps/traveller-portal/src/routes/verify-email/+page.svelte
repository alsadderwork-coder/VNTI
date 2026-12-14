<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const email = $derived(form?.email ?? data.email);
</script>

<Card class="mx-auto max-w-md">
	<CardHeader>
		<CardTitle>Confirm your email</CardTitle>
		<CardDescription>Enter the 6-digit code we sent. In the pilot, open the simulator mailbox at port 5300.</CardDescription>
	</CardHeader>
	<CardContent>
		<form method="POST" action="?/verify" class="grid gap-4">
			{#if form && 'error' in form && form.error}<Alert variant="destructive">{form.error}</Alert>{/if}
			{#if form && 'resent' in form}<Alert>A new code is on its way.</Alert>{/if}
			<Label>Email<Input name="email" type="email" required value={email} /></Label>
			<Label>Code<Input name="code" inputmode="numeric" required maxlength={6} autocomplete="one-time-code" /></Label>
			<div class="flex gap-2">
				<Button type="submit">Confirm</Button>
				<Button type="submit" variant="outline" formaction="?/resend" formnovalidate>Send a new code</Button>
			</div>
		</form>
	</CardContent>
</Card>
