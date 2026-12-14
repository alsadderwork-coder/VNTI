<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { statusLabel, statusVariant } from '#lib/index.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const profile = $derived(data.profile);
	const activeDocument = $derived(profile.documents.find((d) => d.status === 'Active'));
</script>

<div class="grid gap-6">
	<div class="flex items-center justify-between">
		<div>
			<h1 class="text-2xl font-semibold">Your profile</h1>
			<p class="text-sm text-muted-foreground">Reusable across destinations. Each destination receives only what its product needs, with your consent.</p>
		</div>
		<Badge variant={statusVariant(profile.status) as never}>{statusLabel(profile.status)}</Badge>
	</div>

	{#if profile.status === 'DuplicateReview'}
		<Alert title="Under review">Your identity matched another profile. A platform reviewer is checking it; you can apply once it is resolved.</Alert>
	{/if}

	<Card>
		<CardHeader>
			<CardTitle>1. Personal details</CardTitle>
			<CardDescription>As printed in your passport.</CardDescription>
		</CardHeader>
		<CardContent>
			<form method="POST" action="?/personal" class="grid gap-4 sm:grid-cols-2">
				{#if form?.section === 'personal' && form.error}<Alert variant="destructive" class="sm:col-span-2">{form.error}</Alert>{/if}
				{#if form?.section === 'personal' && form.saved}<Alert class="sm:col-span-2">Saved.</Alert>{/if}
				<Label>Given names<Input name="givenNames" required value={profile.personal?.givenNames ?? ''} /></Label>
				<Label>Surname<Input name="surname" required value={profile.personal?.surname ?? ''} /></Label>
				<Label>Date of birth<Input name="dateOfBirth" type="date" required value={profile.personal?.dateOfBirth ?? ''} /></Label>
				<Label>Nationality (3-letter code, e.g. JOR)<Input name="nationality" required maxlength={3} minlength={3} value={profile.personal?.nationality ?? ''} /></Label>
				<div class="sm:col-span-2"><Button type="submit">Save details</Button></div>
			</form>
		</CardContent>
	</Card>

	<Card>
		<CardHeader>
			<CardTitle>2. Passport</CardTitle>
			<CardDescription>Adding a new passport replaces the active one. Authorisations bound to the old passport then ask you to re-link.</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			{#if profile.documents.length}
				<table class="w-full text-sm">
					<thead class="text-left text-muted-foreground">
						<tr><th class="py-1">Number</th><th>Issuer</th><th>Expires</th><th>Chip</th><th>Status</th></tr>
					</thead>
					<tbody>
						{#each profile.documents as doc (doc.id)}
							<tr class="border-t">
								<td class="py-2 font-mono">{doc.numberMasked}</td>
								<td>{doc.issuingCountry}</td>
								<td>{doc.expiresOn}</td>
								<td>{statusLabel(doc.chipStatus)}</td>
								<td><Badge variant={statusVariant(doc.status) as never}>{doc.status}</Badge></td>
							</tr>
						{/each}
					</tbody>
				</table>
			{/if}
			<form method="POST" action="?/document" class="grid gap-4 sm:grid-cols-3">
				{#if form?.section === 'document' && form.error}<Alert variant="destructive" class="sm:col-span-3">{form.error}</Alert>{/if}
				<Label>Issuing state (3-letter code)<Input name="issuingCountry" required maxlength={3} minlength={3} /></Label>
				<Label>Passport number<Input name="number" required /></Label>
				<Label>Expiry date<Input name="expiresOn" type="date" required /></Label>
				<div class="sm:col-span-3">
					<Button type="submit" variant={activeDocument ? 'outline' : 'default'}>{activeDocument ? 'Replace passport' : 'Add passport'}</Button>
				</div>
			</form>
			<p class="text-xs text-muted-foreground">Pilot test numbers: a prefix of FAKE fails authenticity, NOCHIP has no chip, BADCHIP fails chip verification, LOST is reported lost or stolen.</p>
		</CardContent>
	</Card>

	<Card>
		<CardHeader>
			<CardTitle>3. Identity verification</CardTitle>
			<CardDescription>In production this runs in the mobile app with the provider SDK (liveness and face match). The pilot simulates it with a face token.</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			<form method="POST" action="?/identity" class="flex flex-wrap items-end gap-3">
				{#if form?.section === 'identity' && form.error}<Alert variant="destructive" class="w-full">{form.error}</Alert>{/if}
				<Label class="min-w-64 flex-1">Face token<Input name="faceToken" required placeholder="any text; same token on two profiles = duplicate" /></Label>
				<Button type="submit" disabled={!activeDocument}>Verify identity</Button>
			</form>
			<p class="text-xs text-muted-foreground">Tokens containing spoof, lowmatch or nomatch simulate a failed liveness check, a low-confidence match and no match.</p>
			{#if profile.evidence.length}
				<table class="w-full text-sm">
					<thead class="text-left text-muted-foreground">
						<tr><th class="py-1">Evidence</th><th>Outcome</th><th>Confidence</th><th>Provider</th><th>When</th></tr>
					</thead>
					<tbody>
						{#each profile.evidence as e (e.id)}
							<tr class="border-t">
								<td class="py-2">{statusLabel(e.kind)}</td>
								<td><Badge variant={e.outcome === 'Passed' ? 'success' : e.outcome === 'Failed' ? 'destructive' : 'warning'}>{e.outcome}</Badge></td>
								<td>{e.confidence ?? 'n/a'}</td>
								<td>{e.provider}</td>
								<td>{new Date(e.observedAt).toLocaleString()}</td>
							</tr>
						{/each}
					</tbody>
				</table>
			{/if}
		</CardContent>
	</Card>
</div>
