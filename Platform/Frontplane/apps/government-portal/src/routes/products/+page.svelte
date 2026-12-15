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
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { ProductVersionView } from '#lib/types.js';
	import WorkflowDesigner from '#lib/WorkflowDesigner.svelte';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
	let editing = $state<{ id: string; productCode: string; name: string } | null>(null);
	// The definition text: the JSON view and the workflow designer edit the same document.
	let definition = $state('');
	$effect(() => {
		if (form?.definition) definition = form.definition;
	});

	const pretty = (json: string) => JSON.stringify(JSON.parse(json), null, 2);
	function edit(p: ProductVersionView) {
		editing = { id: p.status === 'Draft' ? p.id : '', productCode: p.productCode, name: p.name };
		definition = pretty(p.definitionJson);
	}
</script>

<div class="grid gap-6">
	<div>
		<h1 class="text-2xl font-semibold">{t('nav.products')}</h1>
		<p class="text-sm text-muted-foreground">{t('prod.description')}</p>
	</div>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	{#if data.legalBasis}
		<Card>
			<CardHeader>
				<CardTitle>{t('prod.legal.title')}</CardTitle>
				<CardDescription>{t('prod.legal.lead')}</CardDescription>
			</CardHeader>
			<CardContent class="grid gap-3 text-sm">
				{#if data.legalBasis.goLiveProblems.length}
					<Alert variant="destructive" title={t('prod.legal.blocked')}>
						<ul class="list-disc ps-5">{#each data.legalBasis.goLiveProblems as p (p)}<li>{p}</li>{/each}</ul>
					</Alert>
				{:else}
					<Badge variant="success">{t('prod.legal.complete')}</Badge>
				{/if}
				<dl class="grid gap-1 sm:grid-cols-[12rem_1fr]">
					<dt class="text-muted-foreground">{t('prod.legal.enrolment')}</dt><dd>{data.legalBasis.enrolment ?? '-'}</dd>
					<dt class="text-muted-foreground">{t('prod.legal.retention')}</dt><dd>{data.legalBasis.retention ?? '-'}</dd>
					<dt class="text-muted-foreground">{t('prod.legal.transfer')}</dt><dd>{data.legalBasis.crossBorderTransfer ?? '-'}</dd>
					{#each data.legalBasis.members as m (m)}
						<dt class="text-muted-foreground">{t('prod.legal.exchange', { country: m })}</dt><dd>{data.legalBasis.exchange[m] ?? '-'}</dd>
					{/each}
				</dl>
			</CardContent>
		</Card>
	{/if}

	<Card>
		<CardContent class="pt-5">
			<table class="w-full text-sm">
				<thead class="text-start text-muted-foreground">
					<tr><th class="py-1">{t('apps.product')}</th><th>{t('prod.version')}</th><th>{t('case.name')}</th><th>{t('apps.status')}</th><th>{t('prod.published')}</th><th></th></tr>
				</thead>
				<tbody>
					{#each data.products as p (p.id)}
						<tr class="border-t">
							<td class="py-2 font-mono">{p.productCode}</td>
							<td>{p.versionNumber}</td>
							<td>{p.name}</td>
							<td><Badge variant={p.status === 'Published' ? 'success' : p.status === 'Draft' || p.status === 'AwaitingApproval' ? 'warning' : 'secondary'}>{status(p.status)}</Badge></td>
							<td class="text-xs">{when(p.publishedAt)} {p.publishedBy ?? ''}</td>
							<td class="flex justify-end gap-2 py-2">
								{#if p.status !== 'Retired'}
									<form method="POST" action="?/simulate"><input type="hidden" name="id" value={p.id} /><Button size="sm" variant="ghost" type="submit">{t('prod.simulate')}</Button></form>
								{/if}
								<Button size="sm" variant="outline" onclick={() => edit(p)}>{p.status === 'Draft' ? t('prod.editDraft') : t('prod.newVersion')}</Button>
								{#if p.status === 'Draft'}
									<Button size="sm" variant="ghost" href={`/workflows/${p.id}`}>{t('nav.workflows')}</Button>
									<form method="POST" action="?/publish" class="flex gap-1"><input type="hidden" name="id" value={p.id} /><Input name="changeNote" required minlength={3} maxlength={1000} placeholder={t('des.changeNote')} class="h-8 w-44" /><Button size="sm" type="submit">{t('prod.submit')}</Button></form>
								{:else if p.status === 'AwaitingApproval'}
									{#if p.submittedBy === data.me}
										<span class="text-xs text-muted-foreground">{t('prod.waiting')}</span>
									{:else}
										<form method="POST" action="?/approve"><input type="hidden" name="id" value={p.id} /><Button size="sm" type="submit">{t('prod.approve')}</Button></form>
										<form method="POST" action="?/return" class="flex gap-1"><input type="hidden" name="id" value={p.id} /><Input name="reason" required placeholder={t('common.reason')} class="h-8 w-36" /><Button size="sm" variant="outline" type="submit">{t('prod.return')}</Button></form>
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
				<CardTitle>{t('prod.sim.title', { product: sim.productCode, version: sim.versionNumber })}</CardTitle>
				<CardDescription>
					{t('prod.sim.synthetic')} {sim.comparedWithVersion ? t('prod.sim.compared', { version: sim.comparedWithVersion }) : t('prod.sim.noCompare')}
					{t('prod.sim.neverRefuses')}
				</CardDescription>
			</CardHeader>
			<CardContent>
				<table class="w-full text-sm">
					<thead class="text-start text-muted-foreground">
						<tr><th class="py-1">{t('prod.sim.case')}</th><th>{t('prod.sim.thisVersion')}</th>{#if sim.comparedWithVersion}<th>{t('prod.published')}</th>{/if}<th>{t('prod.sim.notMet')}</th></tr>
					</thead>
					<tbody>
						{#each sim.results as r (r.caseId)}
							<tr class="border-t align-top {r.changed ? 'bg-warning/10' : ''}">
								<td class="py-2">{r.description}{#if r.changed}<Badge variant="warning" class="ms-2">{t('prod.sim.changed')}</Badge>{/if}</td>
								<td><Badge variant={r.route === 'AutoGrantEligible' ? 'success' : 'secondary'}>{status(r.route)}</Badge></td>
								{#if sim.comparedWithVersion}<td>{#if r.currentRoute}<Badge variant={r.currentRoute === 'AutoGrantEligible' ? 'success' : 'secondary'}>{status(r.currentRoute)}</Badge>{/if}</td>{/if}
								<td class="text-xs">
									{#each r.findings.filter((f) => f.outcome !== 'Satisfied') as f (f.ruleId)}
										<div><span class="font-mono">{f.ruleId}</span> {status(f.outcome)}: {f.explanation}</div>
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
				<CardTitle>{editing?.id ? t('prod.editDraft') : t('prod.newDraft')}</CardTitle>
				<CardDescription>{t('prod.editor.help')}</CardDescription>
			</CardHeader>
			<CardContent>
				<form method="POST" action="?/save" class="grid gap-3">
					<input type="hidden" name="id" value={editing?.id ?? ''} />
					<div class="grid gap-3 sm:grid-cols-2">
						<Label>{t('prod.code')}<Input name="productCode" required readonly={!!editing?.id} value={editing?.productCode ?? form?.productCode ?? ''} /></Label>
						<Label>{t('case.name')}<Input name="name" required value={editing?.name ?? form?.name ?? ''} /></Label>
					</div>
					<div class="grid gap-2">
						<h3 class="text-sm font-medium">{t('wf.title')}</h3>
						<WorkflowDesigner bind:definition {t} />
					</div>
					<details>
						<summary class="cursor-pointer text-sm font-medium">{t('prod.definition')}</summary>
						<Textarea name="definition" class="mt-2 h-96 font-mono text-xs" required bind:value={definition} />
					</details>
					<div class="flex gap-2"><Button type="submit">{t('prod.save')}</Button><Button type="button" variant="ghost" onclick={() => (editing = null)}>{t('common.cancel')}</Button></div>
				</form>
			</CardContent>
		</Card>
	{/if}
</div>
