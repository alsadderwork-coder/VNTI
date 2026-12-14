<script lang="ts">
	import { invalidateAll } from '$app/navigation';
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { credentialClaims, statusLabel, statusVariant } from '#lib/index.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const terminal = new Set(['Granted', 'Refused', 'Withdrawn', 'Revoked', 'NotAccepted']);
	const pending = $derived(data.drafts.some((d) => ['Submitting', 'Submitted', 'InAssessment', 'UnderReconsideration'].includes(d.status)));

	// Applications move on the destination's side; refresh while any is in progress.
	$effect(() => {
		if (!pending) return;
		const timer = setInterval(() => invalidateAll(), 5000);
		return () => clearInterval(timer);
	});
</script>

<div class="grid gap-6">
	<div class="flex items-center justify-between">
		<div>
			<h1 class="text-2xl font-semibold">Applications</h1>
			<p class="text-sm text-muted-foreground">Each destination handles its application independently.</p>
		</div>
		<Button href="/apply">New application</Button>
	</div>

	{#if data.submitted}<Alert>Submitted. Each destination confirms receipt and sends its fee quote.</Alert>{/if}
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}

	{#each data.drafts as d (d.id)}
		{@const claims = credentialClaims(d.credentialJws)}
		{@const authz = (claims?.vnti_authz ?? null) as Record<string, unknown> | null}
		<Card>
			<CardHeader>
				<div class="flex items-start justify-between gap-4">
					<div>
						<CardTitle>{d.destination}: {d.productCode} <span class="text-sm font-normal text-muted-foreground">v{d.productVersion}</span></CardTitle>
						<CardDescription>
							{d.applicationNumber ?? 'Number pending'}{d.expedited ? ' · expedited' : ''} · updated {new Date(d.updatedAt).toLocaleString()}
						</CardDescription>
					</div>
					<Badge variant={statusVariant(d.status) as never}>{statusLabel(d.status)}</Badge>
				</div>
			</CardHeader>
			<CardContent class="grid gap-4">
				{#if d.nextAction}<p class="text-sm">{d.nextAction}</p>{/if}

				{#if d.quote}
					<div class="rounded-md border p-3 text-sm">
						{#each d.quote.lines as line (line.code)}
							<div class="flex justify-between"><span>{line.label}</span><span>{line.amount.toFixed(2)} {d.quote.currency}</span></div>
						{/each}
						<div class="mt-1 flex justify-between border-t pt-1 font-medium"><span>Total</span><span>{d.quote.total.toFixed(2)} {d.quote.currency}</span></div>
					</div>
				{/if}

				{#if d.status === 'PaymentRequired' && d.checkoutUrl}
					<div><Button href={d.checkoutUrl}>Pay {d.quote ? `${d.quote.total.toFixed(2)} ${d.quote.currency}` : ''}</Button></div>
				{/if}

				{#if d.status === 'InformationRequested' && d.informationRequest}
					<form method="POST" action="?/respond" class="grid gap-3 rounded-md border p-3">
						<input type="hidden" name="id" value={d.id} />
						<input type="hidden" name="requestId" value={d.informationRequest.id} />
						<div class="text-sm"><span class="font-medium">The destination asks:</span> {d.informationRequest.question}</div>
						<div class="text-xs text-muted-foreground">Respond by {new Date(d.informationRequest.respondBy).toLocaleString()}</div>
						<Label>Your answer<Textarea name="response" required /></Label>
						<div><Button type="submit">Send answer</Button></div>
					</form>
				{/if}

				{#if d.status === 'Refused' && data.reconsideration[`${d.destination}:${d.productCode}`]}
					<details class="rounded-md border p-3">
						<summary class="cursor-pointer text-sm font-medium">Ask {d.destination} to reconsider (within {data.reconsideration[`${d.destination}:${d.productCode}`]} days of the decision)</summary>
						<form method="POST" action="?/reconsider" class="mt-3 grid gap-3">
							<input type="hidden" name="id" value={d.id} />
							<Label>Your grounds<Textarea name="grounds" required maxlength={4000} /></Label>
							<div><Button type="submit" variant="outline">Request reconsideration</Button></div>
						</form>
					</details>
				{/if}

				{#if d.status === 'RequiresRelink'}
					<Alert title="Passport changed">This application is bound to your previous passport. Re-link it to your new passport; the destination is told about the change.</Alert>
					<form method="POST" action="?/relink"><input type="hidden" name="id" value={d.id} /><Button type="submit">Re-link to new passport</Button></form>
				{/if}

				{#if claims}
					<div class="rounded-md border border-success/40 bg-success/5 p-3 text-sm">
						<div class="mb-1 font-medium">Authorisation {String(authz?.number ?? '')}</div>
						<div>Valid until {d.validUntil ? new Date(d.validUntil).toLocaleDateString() : 'n/a'}</div>
						<details class="mt-2">
							<summary class="cursor-pointer text-xs text-muted-foreground">Signed credential (verifiers check it with the destination)</summary>
							<pre class="mt-2 overflow-x-auto text-xs">{JSON.stringify(claims, null, 2)}</pre>
							<textarea readonly class="mt-2 h-20 w-full rounded border bg-background p-2 font-mono text-xs">{d.credentialJws}</textarea>
						</details>
					</div>
				{/if}

				{#if !terminal.has(d.status) && d.status !== 'Submitting'}
					<form method="POST" action="?/withdraw"><input type="hidden" name="id" value={d.id} /><Button type="submit" variant="ghost" size="sm">Withdraw application</Button></form>
				{/if}
			</CardContent>
		</Card>
	{:else}
		<Alert>No applications yet. <a class="underline" href="/apply">Apply</a> to one or more destinations.</Alert>
	{/each}
</div>
