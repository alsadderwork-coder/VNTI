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
	import { page } from '$app/state';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
</script>

<Card class="mx-auto max-w-md">
	<CardHeader>
		<CardTitle>Officer sign-in</CardTitle>
		<CardDescription>Destination {data.country}</CardDescription>
	</CardHeader>
	<CardContent>
		<form method="POST" class="grid gap-4">
			{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
			{#if page.url.searchParams.get('accepted')}<Alert>Invitation accepted. Sign in with your new password.</Alert>{/if}
			<Label>Email<Input name="email" type="email" required autocomplete="username" value={form?.email ?? ''} /></Label>
			<Label>Password<Input name="password" type="password" required autocomplete="current-password" /></Label>
			<Button type="submit">Sign in</Button>
			<a class="text-center text-sm underline" href="/accept-invitation">I have an invitation code</a>
		</form>
	</CardContent>
</Card>
