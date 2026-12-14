<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { label, when } from '#lib/index.js';
	import { scopeLabel } from '#lib/types.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
</script>

<div class="grid gap-6">
	<div>
		<h1 class="text-2xl font-semibold">Requests from other countries</h1>
		<p class="text-sm text-muted-foreground">
			Another participating country asks about one of its applicants who is also known here. You decide under this country's agreements and law. Release only the scopes you allow; the answer is signed by this node and both sides keep an audit record.
		</p>
	</div>

	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}

	<a class="text-sm underline" href={data.all ? '/cross-border' : '/cross-border?all=1'}>{data.all ? 'Show pending only' : 'Show decided requests too'}</a>

	{#each data.requests as r (r.id)}
		<Card>
			<CardHeader>
				<div class="flex flex-wrap items-center justify-between gap-2">
					<CardTitle>From {r.counterpartCountry}, about their application {r.applicationNumber}</CardTitle>
					<Badge variant={(r.status === 'Pending' ? 'warning' : 'outline') as never}>{label(r.status)}</Badge>
				</div>
				<CardDescription>Received {when(r.requestedAt)}.</CardDescription>
			</CardHeader>
			<CardContent class="grid gap-3 text-sm">
				<div class="grid grid-cols-[8rem_1fr] gap-1">
					<div class="text-muted-foreground">Purpose</div><div>{r.purpose}</div>
					<div class="text-muted-foreground">Legal basis</div><div>{r.legalBasis}</div>
					<div class="text-muted-foreground">Asked for</div><div>{r.scope.map(scopeLabel).join(', ')}</div>
					<div class="text-muted-foreground">Requested by</div><div class="font-mono text-xs">{r.requestedBy}</div>
				</div>
				{#if r.status === 'Pending'}
					<form method="POST" action="?/decide" class="grid gap-3 border-t pt-3">
						<input type="hidden" name="id" value={r.id} />
						<fieldset class="grid gap-1">
							<legend class="mb-1 font-medium">Scopes to release (records held here)</legend>
							{#each r.scope as sc (sc)}
								<label class="flex items-center gap-2"><input type="checkbox" name="scope" value={sc} /> {scopeLabel(sc)} ({r.availableRecords?.[sc] ?? 0})</label>
							{/each}
						</fieldset>
						<div class="flex flex-wrap gap-2">
							<Select name="decision" class="w-48">
								<option value="release">Release selected scopes</option>
								<option value="refuse">Refuse</option>
							</Select>
							<Input name="note" required maxlength={500} placeholder="Note to the requesting country (audited)" class="flex-1" />
							<Button type="submit">Record</Button>
						</div>
					</form>
				{:else}
					<div class="text-muted-foreground">
						{label(r.status)} {when(r.decidedAt)}{r.releasedScope.length ? `: ${r.releasedScope.map(scopeLabel).join(', ')}` : ''}. {r.decisionNote ?? ''}
					</div>
				{/if}
			</CardContent>
		</Card>
	{:else}
		<Card><CardContent class="py-6 text-sm text-muted-foreground">No requests.</CardContent></Card>
	{/each}
</div>
