<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { label, when } from '#lib/index.js';
	import type { ProductVersionView } from '#lib/types.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	let editing = $state<{ id: string; productCode: string; name: string; definition: string } | null>(null);

	const pretty = (json: string) => JSON.stringify(JSON.parse(json), null, 2);
	function edit(p: ProductVersionView) {
		editing = { id: p.status === 'Draft' ? p.id : '', productCode: p.productCode, name: p.name, definition: pretty(p.definitionJson) };
	}
</script>

<div class="grid gap-6">
	<div>
		<h1 class="text-2xl font-semibold">Products</h1>
		<p class="text-sm text-muted-foreground">Fees, questions, policy rules and the workflow are versioned. A published version never changes; applications keep the version they were submitted under. Publication needs two supervisors: one submits, another approves.</p>
	</div>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}

	<Card>
		<CardContent class="pt-5">
			<table class="w-full text-sm">
				<thead class="text-start text-muted-foreground">
					<tr><th class="py-1">Product</th><th>Version</th><th>Name</th><th>Status</th><th>Published</th><th></th></tr>
				</thead>
				<tbody>
					{#each data.products as p (p.id)}
						<tr class="border-t">
							<td class="py-2 font-mono">{p.productCode}</td>
							<td>{p.versionNumber}</td>
							<td>{p.name}</td>
							<td><Badge variant={p.status === 'Published' ? 'success' : p.status === 'Draft' || p.status === 'AwaitingApproval' ? 'warning' : 'secondary'}>{label(p.status)}</Badge></td>
							<td class="text-xs">{when(p.publishedAt)} {p.publishedBy ?? ''}</td>
							<td class="flex justify-end gap-2 py-2">
								{#if p.status !== 'Retired'}
									<form method="POST" action="?/simulate"><input type="hidden" name="id" value={p.id} /><Button size="sm" variant="ghost" type="submit">Simulate</Button></form>
								{/if}
								<Button size="sm" variant="outline" onclick={() => edit(p)}>{p.status === 'Draft' ? 'Edit draft' : 'New version from this'}</Button>
								{#if p.status === 'Draft'}
									<form method="POST" action="?/publish"><input type="hidden" name="id" value={p.id} /><Button size="sm" type="submit">Submit for approval</Button></form>
								{:else if p.status === 'AwaitingApproval'}
									{#if p.submittedBy === data.me}
										<span class="text-xs text-muted-foreground">Waiting for a second supervisor</span>
									{:else}
										<form method="POST" action="?/approve"><input type="hidden" name="id" value={p.id} /><Button size="sm" type="submit">Approve and publish</Button></form>
										<form method="POST" action="?/return" class="flex gap-1"><input type="hidden" name="id" value={p.id} /><Input name="reason" required placeholder="Reason" class="h-8 w-36" /><Button size="sm" variant="outline" type="submit">Return</Button></form>
									{/if}
								{/if}
							</td>
						</tr>
					{/each}
				</tbody>
			</table>
		</CardContent>
	</Card>

	{#if form?.simulation}
		{@const sim = form.simulation}
		<Card>
			<CardHeader>
				<CardTitle>Simulation: {sim.productCode} v{sim.versionNumber}</CardTitle>
				<CardDescription>
					Synthetic cases built from the rules (no traveller data). {sim.comparedWithVersion ? `Compared with published v${sim.comparedWithVersion}; changed cases are marked.` : 'No published version to compare with.'}
					A simulation never refuses: anything other than every rule met goes to an officer.
				</CardDescription>
			</CardHeader>
			<CardContent>
				<table class="w-full text-sm">
					<thead class="text-start text-muted-foreground">
						<tr><th class="py-1">Case</th><th>This version</th>{#if sim.comparedWithVersion}<th>Published</th>{/if}<th>Rules not met</th></tr>
					</thead>
					<tbody>
						{#each sim.results as r (r.caseId)}
							<tr class="border-t align-top {r.changed ? 'bg-warning/10' : ''}">
								<td class="py-2">{r.description}{#if r.changed}<Badge variant="warning" class="ms-2">Changed</Badge>{/if}</td>
								<td><Badge variant={r.route === 'AutoGrantEligible' ? 'success' : 'secondary'}>{label(r.route)}</Badge></td>
								{#if sim.comparedWithVersion}<td>{#if r.currentRoute}<Badge variant={r.currentRoute === 'AutoGrantEligible' ? 'success' : 'secondary'}>{label(r.currentRoute)}</Badge>{/if}</td>{/if}
								<td class="text-xs">
									{#each r.findings.filter((f) => f.outcome !== 'Satisfied') as f (f.ruleId)}
										<div><span class="font-mono">{f.ruleId}</span> {label(f.outcome)}: {f.explanation}</div>
									{/each}
								</td>
							</tr>
						{/each}
					</tbody>
				</table>
			</CardContent>
		</Card>
	{/if}

	{#if editing || form?.definition}
		<Card>
			<CardHeader>
				<CardTitle>{editing?.id ? 'Edit draft' : 'New draft version'}</CardTitle>
				<CardDescription>Rule kinds: evidencePassed, chipVerified, checkClear, fundsPerDay, documentValidity, maxStay, nationalityIn. Workflow steps: externalCheck, policy, branch, humanTask, autoGrant, end. Automated steps can grant but never refuse. Optional reconsiderationDays opens a reconsideration window after a refusal.</CardDescription>
			</CardHeader>
			<CardContent>
				<form method="POST" action="?/save" class="grid gap-3">
					<input type="hidden" name="id" value={editing?.id ?? ''} />
					<div class="grid gap-3 sm:grid-cols-2">
						<Label>Product code<Input name="productCode" required readonly={!!editing?.id} value={editing?.productCode ?? form?.productCode ?? ''} /></Label>
						<Label>Name<Input name="name" required value={editing?.name ?? form?.name ?? ''} /></Label>
					</div>
					<Label>Definition (JSON)<Textarea name="definition" class="h-96 font-mono text-xs" required value={editing?.definition ?? form?.definition ?? ''} /></Label>
					<div class="flex gap-2"><Button type="submit">Save draft</Button><Button type="button" variant="ghost" onclick={() => (editing = null)}>Cancel</Button></div>
				</form>
			</CardContent>
		</Card>
	{/if}
</div>
