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

	let { form }: PageProps = $props();
</script>

<Card class="mx-auto max-w-md">
	<CardHeader>
		<CardTitle>Accept a staff invitation</CardTitle>
		<CardDescription>Enter the code from your invitation e-mail and choose a password. Nobody else sees it.</CardDescription>
	</CardHeader>
	<CardContent>
		<form method="POST" class="grid gap-4">
			{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
			<Label>Email<Input name="email" type="email" required autocomplete="username" value={form?.email ?? ''} /></Label>
			<Label>Invitation code<Input name="code" required autocomplete="one-time-code" class="font-mono uppercase" /></Label>
			<Label>New password<Input name="password" type="password" required minlength={15} autocomplete="new-password" /></Label>
			<Label>Repeat the password<Input name="confirm" type="password" required minlength={15} autocomplete="new-password" /></Label>
			<Button type="submit">Accept and set password</Button>
		</form>
	</CardContent>
</Card>
