<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	let kind = $state('Correction');
</script>

<div class="grid gap-6">
	<div>
		<h1 class="text-2xl font-semibold">Your data</h1>
		<p class="text-sm text-muted-foreground">What the VNTI Hub keeps about you. Each destination keeps its own application records under its own law; ask that destination for them.</p>
	</div>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}

	<Card>
		<CardHeader><CardTitle>Download your data</CardTitle><CardDescription>Your profile, passports, verification results, the record of what you agreed to share with each destination, your applications and your requests, as JSON.</CardDescription></CardHeader>
		<CardContent><Button href="/data/export" variant="outline">Download (JSON)</Button></CardContent>
	</Card>

	<Card>
		<CardHeader><CardTitle>Make a request</CardTitle><CardDescription>Correct verified details, restrict use of your profile, or delete it. A platform reviewer decides; legal obligations may limit what can be deleted.</CardDescription></CardHeader>
		<CardContent>
			<form method="POST" action="?/request" class="grid gap-4">
				<Label>Request<Select name="kind" bind:value={kind}>
					<option value="Correction">Correct my verified details</option>
					<option value="Restriction">Restrict use of my profile</option>
					<option value="Deletion">Delete my profile</option>
				</Select></Label>
				{#if kind === 'Correction'}
					<div class="grid gap-4 sm:grid-cols-2">
						<Label>Given names<Input name="givenNames" required value={data.personal?.givenNames ?? ''} /></Label>
						<Label>Surname<Input name="surname" required value={data.personal?.surname ?? ''} /></Label>
						<Label>Date of birth<Input name="dateOfBirth" type="date" required value={data.personal?.dateOfBirth ?? ''} /></Label>
						<Label>Nationality (3-letter code)<Input name="nationality" required minlength={3} maxlength={3} value={data.personal?.nationality ?? ''} /></Label>
					</div>
				{:else if kind === 'Deletion'}
					<Alert>After approval you can no longer sign in. Your personal data in the Hub is erased after a hold period; verification outcomes and the audit trail are kept without your personal details.</Alert>
				{/if}
				<Label>Reason<Textarea name="reason" required maxlength={2000} /></Label>
				<div><Button type="submit">Send request</Button></div>
			</form>
		</CardContent>
	</Card>

	{#if data.requests.length}
		<Card>
			<CardHeader><CardTitle>Your requests</CardTitle></CardHeader>
			<CardContent class="grid gap-3 text-sm">
				{#each data.requests as r (r.id)}
					<div class="rounded-md border p-3">
						<div class="flex justify-between"><span class="font-medium">{r.kind}</span><Badge variant={r.status === 'Approved' ? 'success' : r.status === 'Rejected' ? 'destructive' : 'secondary'}>{r.status}</Badge></div>
						<div class="text-xs text-muted-foreground">Sent {new Date(r.createdAt).toLocaleString()}</div>
						<div>{r.reason}</div>
						{#if r.proposed}<div class="text-xs">Proposed: {r.proposed.givenNames} {r.proposed.surname}, {r.proposed.dateOfBirth}, {r.proposed.nationality}</div>{/if}
						{#if r.decisionNote}<div class="mt-1">Decision: {r.decisionNote}</div>{/if}
						{#if r.erasureDueAt}<div class="text-xs text-muted-foreground">Erasure scheduled for {new Date(r.erasureDueAt).toLocaleDateString()}</div>{/if}
					</div>
				{/each}
			</CardContent>
		</Card>
	{/if}
</div>
