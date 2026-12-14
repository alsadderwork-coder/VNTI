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
	import { when } from '#lib/index.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
</script>

<div class="grid gap-6">
	<div>
		<h1 class="text-2xl font-semibold">Verifiers</h1>
		<p class="text-sm text-muted-foreground">Carriers and border systems that check authorisations. Each signs in with its own key (private_key_jwt) and sees only its claim set.</p>
	</div>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	<Card>
		<CardContent class="pt-5">
			<table class="w-full text-sm">
				<thead class="text-start text-muted-foreground"><tr><th class="py-1">Client id</th><th>Name</th><th>Claim set</th><th>Active</th><th>Registered</th></tr></thead>
				<tbody>
					{#each data.verifiers as v (v.id)}
						<tr class="border-t">
							<td class="py-2 font-mono">{v.clientId}</td>
							<td>{v.name}</td>
							<td><Badge variant="outline">{v.claimSet}</Badge></td>
							<td>{v.active ? 'Yes' : 'No'}</td>
							<td>{when(v.createdAt)}</td>
						</tr>
					{/each}
				</tbody>
			</table>
		</CardContent>
	</Card>
	<Card>
		<CardHeader><CardTitle>Register a verifier</CardTitle><CardDescription>Paste the verifier's public key as a JWK. The private key stays with the verifier.</CardDescription></CardHeader>
		<CardContent>
			<form method="POST" action="?/register" class="grid gap-3">
				<div class="grid gap-3 sm:grid-cols-3">
					<Label>Client id<Input name="clientId" required /></Label>
					<Label>Name<Input name="name" required /></Label>
					<Label>Claim set<Select name="claimSet"><option value="carrier">carrier (valid or not)</option><option value="border">border (adds number, product, holder)</option></Select></Label>
				</div>
				<Label>Public JWK<Textarea name="publicJwk" required class="font-mono text-xs" /></Label>
				<div><Button type="submit">Register</Button></div>
			</form>
		</CardContent>
	</Card>
</div>
