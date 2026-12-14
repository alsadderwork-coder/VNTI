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
		<CardTitle>Create your account</CardTitle>
		<CardDescription>Use a password of at least 15 characters. We send a code to confirm your email.</CardDescription>
	</CardHeader>
	<CardContent>
		<form method="POST" class="grid gap-4">
			{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
			<Label>Name<Input name="displayName" autocomplete="name" /></Label>
			<Label>Email<Input name="email" type="email" required autocomplete="email" value={form?.email ?? ''} /></Label>
			<Label>Password<Input name="password" type="password" required minlength={15} autocomplete="new-password" /></Label>
			<Button type="submit">Create account</Button>
		</form>
	</CardContent>
</Card>
