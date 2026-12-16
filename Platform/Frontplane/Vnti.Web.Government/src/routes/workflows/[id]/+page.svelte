<script lang="ts">
	import { untrack } from 'svelte';
	import { enhance } from '$app/forms';
	import { page } from '$app/state';
	import { toast } from 'svelte-sonner';
	import { ArrowLeft, Save, Send, CheckCheck, Undo2, FlaskConical, Braces, Workflow, Play, ShieldCheck, TriangleAlert, Luggage } from '@lucide/svelte';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Tabs from '@vnti/ui/tabs.svelte';
	import Dialog from '@vnti/ui/dialog.svelte';
	import FlowDesigner from '#lib/designer/FlowDesigner.svelte';
	import type { DryRunResult, Validation } from '#lib/designer/types.js';
	import type { Step } from '#lib/workflow.js';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, status, f } = $derived(i18n(page.data.locale));
	const locale = $derived(page.data.locale as 'en' | 'ar');

	const version = $derived(data.version);
	const editable = $derived(version.status === 'Draft');
	// The designer edits the definition as designed: block steps stay blocks until the version is submitted.
	const initial = untrack(() => JSON.parse(data.version.designJson ?? data.version.definitionJson) as Record<string, unknown> & { workflow?: { steps: Step[]; tripEntry?: string | null } });
	let definition = $state(initial);
	let steps = $state<Step[]>(initial.workflow?.steps ?? []);
	// ADR-041: where a declared trip reopens the run; none means the destination answers from its record alone.
	let tripEntry = $state<string | null>(initial.workflow?.tripEntry ?? null);
	let name = $state(untrack(() => data.version.name));
	let tab = $state('design');
	let validation = $state<Validation>({ issues: [], productProblems: [] });
	let saving = $state(false);
	let dirty = $state(false);
	let submitOpen = $state(false);
	let returnOpen = $state(false);
	let jsonText = $state('');

	function current() {
		return { ...$state.snapshot(definition), workflow: { ...(definition.workflow ?? {}), steps: $state.snapshot(steps), tripEntry: tripEntry || null } };
	}

	async function op<T>(body: Record<string, unknown>): Promise<T> {
		const response = await fetch(`/workflows/${version.id}/ops`, { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(body) });
		const result = await response.json();
		if (!response.ok) throw new Error(result.error ?? response.statusText);
		return result as T;
	}

	// Checks the definition as the author edits it, a moment after the last change.
	let timer: ReturnType<typeof setTimeout> | undefined;
	let first = true;
	$effect(() => {
		JSON.stringify(steps);
		void tripEntry;
		if (first) first = false;
		else dirty = true;
		clearTimeout(timer);
		timer = setTimeout(async () => {
			try {
				validation = await op<Validation>({ op: 'validate', definition: current() });
			} catch {
				/* shown on save */
			}
		}, 600);
	});

	async function save() {
		saving = true;
		try {
			await op({ op: 'save', name, definition: current() });
			dirty = false;
			toast.success(t('des.saved'));
		} catch (e) {
			toast.error((e as Error).message);
		} finally {
			saving = false;
		}
	}

	// Dry run (ADR-038 C8)
	let script = $state({ caseId: untrack(() => data.cases[0]?.id ?? 'baseline'), firstVisit: false, expedited: false, humanOutcome: 'grant', activities: {} as Record<string, string>, httpStatus: {} as Record<string, number>, timedOut: [] as string[], tripMode: '' });
	let result = $state<DryRunResult | null>(null);
	let showRun = $state(true);
	const run = $derived(showRun && result ? new Map(result.steps.map((s) => [s.stepId.split(':')[0], { outcome: s.outcome, order: s.order }])) : null);
	const activitySteps = $derived([...new Set(steps.filter((s) => s.type === 'activity' && s.activity).map((s) => s.activity!))]);
	async function dryRun() {
		if (dirty && editable) await save();
		try {
			const snapshot = $state.snapshot(script);
			result = await op<DryRunResult>({ op: 'dryRun', script: { ...snapshot, tripMode: snapshot.tripMode || null } });
			showRun = true;
			toast.success(t('des.dryRunDone', { status: result.status }));
		} catch (e) {
			toast.error((e as Error).message);
		}
	}

	$effect(() => {
		if (form?.error) toast.error(form.error);
		if (form?.done) toast.success(form.done);
	});
	$effect(() => {
		if (tab === 'json') jsonText = JSON.stringify(current(), null, 2);
	});
	function applyJson() {
		try {
			const parsed = JSON.parse(jsonText);
			definition = parsed;
			steps = parsed.workflow?.steps ?? [];
			tripEntry = parsed.workflow?.tripEntry ?? null;
			toast.success(t('des.jsonApplied'));
		} catch {
			toast.error(t('prod.done.invalidJson'));
		}
	}
	const issueCount = $derived(validation.issues.length + validation.productProblems.length);
</script>

<svelte:window onbeforeunload={(e) => dirty && editable && e.preventDefault()} />

<div class="grid h-full gap-3">
	<div class="flex flex-wrap items-center gap-3 animate-enter">
		<a class={buttonClass('ghost', 'sm')} href="/workflows" aria-label={t('common.back')}><ArrowLeft class="size-4 rtl:rotate-180" /></a>
		<span class="brand-gradient flex size-9 items-center justify-center rounded-lg text-white"><Workflow class="size-4" /></span>
		<div class="grid min-w-0">
			{#if editable}
				<input class="min-w-56 rounded-md bg-transparent text-lg font-semibold outline-none focus:ring-2 focus:ring-ring" bind:value={name} oninput={() => (dirty = true)} aria-label={t('case.name')} />
			{:else}
				<span class="text-lg font-semibold">{name}</span>
			{/if}
			<span class="text-xs text-muted-foreground"><code>{version.productCode}</code> v{version.versionNumber} · {f.dateTime(version.createdAt)}</span>
		</div>
		<Badge variant={version.status === 'Published' ? 'success' : version.status === 'Retired' ? 'secondary' : 'warning'}>{status(version.status)}</Badge>
		{#if issueCount}
			<Badge variant="destructive"><TriangleAlert class="size-3" />{t('des.issues', { count: issueCount })}</Badge>
		{:else}
			<Badge variant="success"><ShieldCheck class="size-3" />{t('des.valid')}</Badge>
		{/if}
		<div class="ms-auto flex flex-wrap gap-2">
			{#if editable}
				<Button size="sm" variant="outline" onclick={save} disabled={saving || !dirty}><Save class="size-4" />{t('prod.save')}</Button>
				<Button size="sm" onclick={() => (submitOpen = true)} disabled={dirty || issueCount > 0}><Send class="size-4" />{t('prod.submit')}</Button>
			{:else if version.status === 'AwaitingApproval'}
				{#if version.submittedBy === data.me}
					<span class="self-center text-xs text-muted-foreground">{t('prod.waiting')}</span>
				{:else}
					<form method="POST" action="?/approve" use:enhance><Button size="sm" type="submit"><CheckCheck class="size-4" />{t('prod.approve')}</Button></form>
					<Button size="sm" variant="outline" onclick={() => (returnOpen = true)}><Undo2 class="size-4" />{t('prod.return')}</Button>
				{/if}
			{/if}
		</div>
	</div>
	{#if version.changeNote}
		<Alert title={t('des.changeNote')}>{version.changeNote}</Alert>
	{/if}

	<Tabs
		bind:value={tab}
		items={[
			{ value: 'design', label: t('des.tab.design'), icon: Workflow },
			{ value: 'test', label: t('des.tab.test'), icon: FlaskConical },
			{ value: 'json', label: t('des.tab.json'), icon: Braces }
		]} />

	{#if tab === 'design'}
		<div class="flex flex-wrap items-center gap-3 rounded-xl border bg-card px-4 py-2.5 text-sm animate-enter">
			<label class="flex items-center gap-2 font-medium" for="trip-entry"><Luggage class="size-4" />{t('des.trip.entry')}</label>
			<select id="trip-entry" class="h-8 rounded-lg border bg-card px-2 text-sm" bind:value={tripEntry} disabled={!editable}>
				<option value={null}>{t('des.trip.none')}</option>
				{#each steps.slice(1).filter((s) => s.type !== 'end') as s (s.id)}<option value={s.id}>{s.name ?? s.id}</option>{/each}
			</select>
			<span class="text-xs text-muted-foreground">{t('des.trip.help')}</span>
		</div>
		<div class="h-[calc(100vh-15rem)] min-h-[34rem]">
			<FlowDesigner {tripEntry} bind:steps catalogue={data.catalogue} connections={data.connections} blocks={data.blocks} issues={validation.issues} {run} readonly={!editable} {locale} {t} />
		</div>
		{#if validation.productProblems.length}
			<Alert variant="destructive" title={t('des.productProblems')}>
				<ul class="list-disc ps-5 text-sm">{#each validation.productProblems as p (p)}<li>{p}</li>{/each}</ul>
			</Alert>
		{/if}
	{:else if tab === 'test'}
		<div class="grid gap-4 lg:grid-cols-[22rem_minmax(0,1fr)]">
			<div class="grid content-start gap-3 rounded-xl border bg-card p-4 animate-enter">
				<p class="text-xs text-muted-foreground">{t('des.dryRunHelp')}</p>
				<label class="grid gap-1 text-xs font-medium">
					{t('prod.sim.case')}
					<select class="h-9 rounded-md border bg-background px-2 text-sm" bind:value={script.caseId}>
						{#each data.cases as c (c.id)}<option value={c.id}>{c.description}</option>{/each}
					</select>
				</label>
				<label class="flex items-center gap-2 text-sm"><input type="checkbox" bind:checked={script.firstVisit} />{t('des.firstVisit')}</label>
				<label class="flex items-center gap-2 text-sm"><input type="checkbox" bind:checked={script.expedited} />{t('des.expedited')}</label>
				{#each activitySteps as a (a)}
					{@const d = data.catalogue.activities.find((x) => x.code === a)}
					<label class="grid gap-1 text-xs font-medium">
						{d?.name[locale] ?? a}
						<select class="h-8 rounded-md border bg-background px-2 text-sm" value={script.activities[a] ?? ''} onchange={(e) => (script.activities = { ...script.activities, [a]: e.currentTarget.value })}>
							<option value="">{t('des.default')}</option>
							{#each d?.results ?? [] as r (r)}<option value={r}>{r}</option>{/each}
						</select>
					</label>
				{/each}
				{#each steps.filter((s) => s.type === 'http') as s (s.id)}
					<label class="grid gap-1 text-xs font-medium">
						{t('des.httpStatusOf', { step: s.name ?? s.id })}
						<input class="h-8 rounded-md border bg-background px-2 text-sm" type="number" min="100" max="599" placeholder="200" onchange={(e) => (script.httpStatus = { ...script.httpStatus, [s.id]: Number(e.currentTarget.value) })} />
					</label>
				{/each}
				<label class="grid gap-1 text-xs font-medium">
					{t('des.officerDecides')}
					<select class="h-8 rounded-md border bg-background px-2 text-sm" bind:value={script.humanOutcome}>
						{#each data.catalogue.outcomes as o (o)}<option value={o}>{t(`des.outcome.${o}`)}</option>{/each}
					</select>
				</label>
				{#if tripEntry}
					<!-- ADR-041, O15: after the grant, follow a declared trip down the trip path. -->
					<label class="grid gap-1 text-xs font-medium">
						{t('des.tripDry')}
						<select class="h-8 rounded-md border bg-background px-2 text-sm" bind:value={script.tripMode}>
							<option value="">{t('des.tripDryNone')}</option>
							{#each ['air', 'sea', 'land'] as m (m)}<option value={m}>{t(`des.tripMode.${m}`)}</option>{/each}
						</select>
					</label>
				{/if}
				<Button onclick={dryRun}><Play class="size-4" />{t('des.runDry')}</Button>
			</div>
			<div class="grid content-start gap-3">
				{#if result}
					<div class="flex items-center gap-3 animate-enter">
						<Badge variant={result.status === 'completed' ? 'success' : result.status === 'refused' ? 'secondary' : 'destructive'}>{t(`des.result.${result.status}`)}</Badge>
						<label class="flex items-center gap-2 text-sm"><input type="checkbox" bind:checked={showRun} />{t('des.showOnCanvas')}</label>
						<Button size="sm" variant="ghost" onclick={() => (tab = 'design')}>{t('des.tab.design')}</Button>
					</div>
					<ol class="relative grid gap-2 border-s ps-5 stagger">
						{#each result.steps as s (s.order)}
							<li class="relative rounded-lg border bg-card px-3 py-2 text-sm">
								<span class="absolute -start-[1.65rem] top-2.5 flex size-5 items-center justify-center rounded-full bg-primary text-[10px] font-semibold text-primary-foreground">{s.order}</span>
								<div class="flex flex-wrap items-center gap-2"><code class="text-xs">{s.stepId}</code><Badge variant="secondary">{s.type}</Badge><span class="font-medium">{s.outcome}</span></div>
								{#if s.detail}<div class="text-xs text-muted-foreground">{s.detail}</div>{/if}
							</li>
						{/each}
					</ol>
					{#if result.findings.length}
						<div class="rounded-xl border bg-card p-3 text-sm">
							<div class="mb-1 font-medium">{t('des.findings')}</div>
							{#each result.findings as fi (fi.ruleId)}<div class="text-xs"><code>{fi.ruleId}</code> {status(fi.outcome)}: {fi.explanation}</div>{/each}
						</div>
					{/if}
				{:else}
					<div class="rounded-xl border border-dashed p-10 text-center text-sm text-muted-foreground">{t('des.noDryRun')}</div>
				{/if}
			</div>
		</div>
	{:else}
		<div class="grid gap-2">
			<textarea class="h-[60vh] rounded-xl border bg-card p-3 font-mono text-xs" bind:value={jsonText} readonly={!editable}></textarea>
			{#if editable}<Button class="justify-self-start" variant="outline" onclick={applyJson}>{t('des.applyJson')}</Button>{/if}
		</div>
	{/if}
</div>

<Dialog bind:open={submitOpen} title={t('des.submitTitle')} description={t('des.submitHelp')}>
	<form method="POST" action="?/submit" class="grid gap-3" use:enhance={() => async ({ update }) => { submitOpen = false; await update(); }}>
		<textarea name="changeNote" required minlength="3" maxlength="1000" class="min-h-28 rounded-md border bg-background p-2 text-sm" placeholder={t('des.changeNotePlaceholder')}></textarea>
		<Button type="submit"><Send class="size-4" />{t('prod.submit')}</Button>
	</form>
</Dialog>
<Dialog bind:open={returnOpen} title={t('prod.return')}>
	<form method="POST" action="?/return" class="grid gap-3" use:enhance={() => async ({ update }) => { returnOpen = false; await update(); }}>
		<textarea name="reason" required class="min-h-24 rounded-md border bg-background p-2 text-sm" placeholder={t('common.reason')}></textarea>
		<Button type="submit" variant="outline"><Undo2 class="size-4" />{t('prod.return')}</Button>
	</form>
</Dialog>
