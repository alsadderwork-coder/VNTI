<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { label, statusVariant, when } from '#lib/index.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const options = (status: string) =>
		status === 'Suspended' ? ['Active', 'Revoked'] : status === 'Revoked' || status === 'Expired' ? [] : ['Suspended', 'Revoked'];
</script>

<div class="grid gap-4">
	<h1 class="text-2xl font-semibold">Authorisations</h1>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	<Card>
		<CardContent class="pt-5">
			<table class="w-full text-sm">
				<thead class="text-start text-muted-foreground">
					<tr><th class="py-1">Number</th><th>Application</th><th>Product</th><th>Valid until</th><th>Status</th><th>Change</th></tr>
				</thead>
				<tbody>
					{#each data.authorisations as a (a.id)}
						<tr class="border-t align-top">
							<td class="py-2 font-mono">{a.authorisationNumber}</td>
							<td><a class="font-mono underline" href={`/applications/${a.applicationId}`}>{a.applicationNumber}</a></td>
							<td>{a.productCode}</td>
							<td>{when(a.validUntil)}</td>
							<td><Badge variant={statusVariant(a.status) as never}>{label(a.status)}</Badge></td>
							<td>
								{#if options(a.status).length}
									<form method="POST" action="?/status" class="flex flex-wrap gap-2">
										<input type="hidden" name="id" value={a.id} />
										<input type="hidden" name="number" value={a.authorisationNumber} />
										<Select name="status" class="w-32">
											{#each options(a.status) as o (o)}<option value={o}>{o === 'Active' ? 'Reinstate' : o === 'Suspended' ? 'Suspend' : 'Revoke'}</option>{/each}
										</Select>
										<Input name="reason" required placeholder="Reason" class="w-48" />
										<Button type="submit" size="sm" variant="outline">Apply</Button>
									</form>
								{/if}
							</td>
						</tr>
					{:else}
						<tr><td colspan="6" class="py-6 text-center text-muted-foreground">No authorisations yet.</td></tr>
					{/each}
				</tbody>
			</table>
		</CardContent>
	</Card>
</div>
