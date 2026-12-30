<script lang="ts">
	import { goto } from '$app/navigation';
	import EditorHeader from '#lib/EditorHeader.svelte';
	import { inputClass } from '@vnti/ui/input.svelte';
	import { selectClass } from '@vnti/ui/select.svelte';
	import { textareaClass } from '@vnti/ui/textarea.svelte';
	import { cn } from '@vnti/ui/utils';
	import Label from '@vnti/ui/label.svelte';
	import { untrack } from 'svelte';
	import { enhance } from '@vnti/ui/enhance';
	import { page } from '$app/state';
	import { toast } from 'svelte-sonner';
	import { Save, Send, CheckCheck, Undo2, FlaskConical, Braces, Workflow, Play, ShieldCheck, TriangleAlert, Luggage, Flag, Plus, Trash2 } from '@lucide/svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Tabs from '@vnti/ui/tabs.svelte';
	import Dialog from '@vnti/ui/dialog.svelte';
	import FlowDesigner from '#lib/designer/FlowDesigner.svelte';
	import DefaultFlowBar from '#lib/designer/DefaultFlowBar.svelte';
	import type { DryRunResult, Validation } from '#lib/designer/types.js';
	import SimulationCard from '#lib/products/SimulationCard.svelte';
	import { stepsOf, type Step } from '#lib/workflow.js';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, status, f } = $derived(i18n(page.data.locale));
	const locale = $derived(page.data.locale as 'en' | 'ar');

	const version = $derived(data.version);
	const editable = $derived(version.status === 'Draft');
	// The designer edits the definition as designed: block steps stay blocks until the version is submitted.
	type Flow = { steps: Step[]; tripEntry?: string | null; tripAutoClear?: boolean };
	type Variant = { name: string; nationalities: string[]; workflow: Flow };
	const initial = untrack(() => JSON.parse(data.version.designJson ?? data.version.definitionJson) as Record<string, unknown> & { workflow?: Flow; nationalityWorkflows?: Variant[] | null });
	let definition = $state(initial);
	// ADR-049 decision 6: workflows for applicants of named nationalities; the product's own workflow applies to everyone else.
	let mainFlow = $state<Flow>(untrack(() => initial.workflow ?? { steps: [] }));
	let variants = $state<Variant[]>(untrack(() => initial.nationalityWorkflows ?? []));
	let activeFlow = $state(-1);
	let steps = $state<Step[]>(initial.workflow?.steps ?? []);
	// ADR-041: where a declared trip reopens the run; none means the destination answers from its record alone.
	let tripEntry = $state<string | null>(initial.workflow?.tripEntry ?? null);
	// ADR-063: off holds a trip that passed every check for an officer instead of answering "clear" at once.
	let tripAutoClear = $state<boolean>(initial.workflow?.tripAutoClear ?? true);
	let nationalitiesText = $state('');

	function live(): Flow {
		return { ...$state.snapshot(activeFlow < 0 ? mainFlow : variants[activeFlow].workflow), steps: $state.snapshot(steps), tripEntry: tripEntry || null, tripAutoClear };
	}
	function selectFlow(index: number) {
		const now = live();
		if (activeFlow < 0) mainFlow = now;
		else variants[activeFlow].workflow = now;
		activeFlow = index;
		const next = index < 0 ? mainFlow : variants[index].workflow;
		steps = next.steps ?? [];
		tripEntry = next.tripEntry ?? null;
		tripAutoClear = next.tripAutoClear ?? true;
		nationalitiesText = index < 0 ? '' : variants[index].nationalities.join(', ');
	}
	function addVariant() {
		variants = [...variants, { name: t('des.variant.newName', { n: variants.length + 1 }), nationalities: [], workflow: { ...$state.snapshot(mainFlow), ...(activeFlow < 0 ? live() : {}) } }];
		selectFlow(variants.length - 1);
	}
	function removeVariant() {
		const index = activeFlow;
		selectFlow(-1);
		variants = variants.filter((_, i) => i !== index);
		dirty = true;
	}
	function setNationalities(text: string) {
		nationalitiesText = text;
		variants[activeFlow].nationalities = text.split(/[\s,]+/).map((c) => c.trim().toUpperCase()).filter(Boolean);
		dirty = true;
	}
	let name = $state(untrack(() => data.version.name));
	// ADR-093: an application and a trip clearance each on a tab of their own; ?tab=trip opens the second.
	let tab = $state(untrack(() => (page.url.searchParams.get('tab') === 'trip' ? 'trip' : 'application')));
	let validation = $state<Validation>({ issues: [], productProblems: [] });
	let saving = $state(false);
	let dirty = $state(false);
	let submitOpen = $state(false);
	let returnOpen = $state(false);
	let jsonText = $state('');

	function current() {
		const now = live();
		const others = $state.snapshot(variants).map((v, i) => (i === activeFlow ? { ...v, workflow: now } : v));
		return { ...$state.snapshot(definition), workflow: activeFlow < 0 ? now : $state.snapshot(mainFlow), nationalityWorkflows: others.length ? others : null };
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
		JSON.stringify(variants.map((v) => [v.name, v.nationalities]));
		void tripEntry;
		void tripAutoClear;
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
			// ADR-059: back to the table page once the change is saved.
			await goto('/workflows?done=des.saved');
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
	});
	$effect(() => {
		if (tab === 'json') jsonText = JSON.stringify(current(), null, 2);
	});
	function applyJson() {
		try {
			const parsed = JSON.parse(jsonText);
			definition = parsed;
			mainFlow = parsed.workflow ?? { steps: [] };
			variants = parsed.nationalityWorkflows ?? [];
			activeFlow = -1;
			nationalitiesText = '';
			steps = parsed.workflow?.steps ?? [];
			tripEntry = parsed.workflow?.tripEntry ?? null;
			tripAutoClear = parsed.workflow?.tripAutoClear ?? true;
			toast.success(t('des.jsonApplied'));
		} catch {
			toast.error(t('prod.done.invalidJson'));
		}
	}
	const issueCount = $derived(validation.issues.length + validation.productProblems.length);
</script>

<svelte:window onbeforeunload={(e) => dirty && editable && e.preventDefault()} />

<div class="grid gap-3">
	<EditorHeader backHref="/workflows" backLabel={t('common.back')} icon={Workflow} bind:name nameLabel={t('case.name')} {editable} onedit={() => (dirty = true)}>
		{#snippet detail()}<code>{version.productCode}</code> v{version.versionNumber} · {f.dateTime(version.createdAt)}{/snippet}
		{#snippet badges()}
		<Badge variant={version.status === 'Published' ? 'success' : version.status === 'Retired' ? 'secondary' : 'warning'}>{status(version.status)}</Badge>
		{#if issueCount}
			<Badge variant="destructive"><TriangleAlert class="size-3" />{t('des.issues', { count: issueCount })}</Badge>
		{:else}
			<Badge variant="success"><ShieldCheck class="size-3" />{t('des.valid')}</Badge>
		{/if}
		{/snippet}
		{#snippet actions()}
			{#if editable}
				<Button size="sm" variant="outline" onclick={save} disabled={saving || !dirty}><Save class="size-4" />{t('prod.save')}</Button>
				<Button size="sm" onclick={() => (submitOpen = true)} disabled={dirty || issueCount > 0}><Send class="size-4" />{t('prod.submit')}</Button>
				<form method="POST" action="?/remove" onsubmit={(e) => { if (!confirm(t('common.deleteDraftConfirm'))) e.preventDefault(); }}><Button size="sm" variant="ghost" type="submit" class="text-destructive"><Trash2 class="size-4" />{t('common.deleteDraft')}</Button></form>
			{:else if version.status === 'AwaitingApproval'}
				{#if version.submittedBy === data.me}
					<span class="self-center text-xs text-muted-foreground">{t('prod.waiting')}</span>
				{:else}
					<form method="POST" action="?/approve" use:enhance><Button size="sm" type="submit"><CheckCheck class="size-4" />{t('prod.approve')}</Button></form>
					<Button size="sm" variant="outline" onclick={() => (returnOpen = true)}><Undo2 class="size-4" />{t('prod.return')}</Button>
				{/if}
			{/if}
		{/snippet}
	</EditorHeader>
	{#if version.changeNote}
		<Alert title={t('des.changeNote')}>{version.changeNote}</Alert>
	{/if}

	<Tabs
		bind:value={tab}
		items={[
			{ value: 'application', label: t('des.tab.application'), icon: Workflow },
			{ value: 'trip', label: t('des.tab.trip'), icon: Luggage },
			{ value: 'test', label: t('des.tab.test'), icon: FlaskConical },
			{ value: 'json', label: t('des.tab.json'), icon: Braces }
		]} />

	{#if tab === 'application' || tab === 'trip'}
		<div class="grid gap-2 rounded-xl border bg-card px-4 py-2.5 text-sm animate-enter">
			<div class="flex flex-wrap items-center gap-2">
				<span class="flex items-center gap-2 font-medium"><Flag class="size-4" />{t('des.variant.label')}</span>
				<Button size="sm" variant={activeFlow < 0 ? 'default' : 'outline'} onclick={() => selectFlow(-1)}>{t('des.variant.default')}</Button>
				{#each variants as v, i (i)}
					<Button size="sm" variant={activeFlow === i ? 'default' : 'outline'} onclick={() => selectFlow(i)}>{v.name}{#if v.nationalities.length}<span class="font-mono text-xs opacity-80">{v.nationalities.join(' ')}</span>{/if}</Button>
				{/each}
				{#if editable && variants.length < 10}<Button size="sm" variant="ghost" onclick={addVariant}><Plus class="size-4" />{t('des.variant.add')}</Button>{/if}
			</div>
			{#if activeFlow >= 0}
				<div class="flex flex-wrap items-end gap-3">
					<Label>{t('des.variant.name')}<input class={cn(inputClass, 'sm:w-56')} maxlength="60" bind:value={variants[activeFlow].name} oninput={() => (dirty = true)} disabled={!editable} /></Label>
					<Label>{t('des.variant.nationalities')}<input class={cn(inputClass, 'font-mono sm:w-72')} placeholder="JAM, GUY" value={nationalitiesText} oninput={(e) => setNationalities(e.currentTarget.value)} disabled={!editable} /></Label>
					{#if editable}<Button size="sm" variant="outline" onclick={removeVariant}><Trash2 class="size-4" />{t('des.variant.remove')}</Button>{/if}
				</div>
				<p class="text-xs text-muted-foreground">{t('des.variant.help')}</p>
			{/if}
		</div>
		{#if tab === 'trip'}
			<div class="flex flex-wrap items-center gap-3 rounded-xl border bg-card px-4 py-2.5 text-sm animate-enter">
				<label class="flex items-center gap-2 font-medium" for="trip-entry"><Luggage class="size-4" />{t('des.trip.entry')}</label>
				<select id="trip-entry" class={cn(selectClass, 'sm:w-64')} bind:value={tripEntry} disabled={!editable}>
					<option value={null}>{t('des.trip.none')}</option>
					{#each steps.slice(1).filter((s) => s.type !== 'end') as s (s.id)}<option value={s.id}>{s.name ?? s.id}</option>{/each}
				</select>
				<span class="text-xs text-muted-foreground">{t('des.trip.help')}</span>
			</div>
			<p class="px-1 text-xs text-muted-foreground">{t('des.trip.settings')} <a class="text-primary hover:underline" href="/settings?tab=checks">{t('nav.settings')}</a></p>
		{:else}
			<DefaultFlowBar steps={stepsOf(steps, tripEntry, 'application')} catalogue={data.catalogue} {locale} {t} />
		{/if}
		<div class="lg:h-[calc(100dvh-17rem)] lg:min-h-[34rem]">
			{#key tab}
				<FlowDesigner bind:tripEntry part={tab === 'trip' ? 'trip' : 'application'} bind:steps catalogue={data.catalogue} connections={data.connections} blocks={data.blocks} issues={validation.issues} {run} readonly={!editable} {locale} {t} />
			{/key}
		</div>
		{#if validation.productProblems.length}
			<Alert variant="destructive" title={t('des.productProblems')}>
				<ul class="list-disc ps-5 text-sm">{#each validation.productProblems as p (p)}<li>{p}</li>{/each}</ul>
			</Alert>
		{/if}
	{:else if tab === 'test'}
		<div class="flex flex-wrap items-center gap-3 rounded-xl border bg-card p-4">
			<p class="min-w-0 flex-1 text-xs text-muted-foreground">{t('prod.sim.synthetic')}</p>
			<form method="POST" action="?/simulate" use:enhance={() => async ({ update }) => update({ reset: false })}><Button size="sm" variant="outline" type="submit"><FlaskConical class="size-4" />{t('prod.simulate')}</Button></form>
		</div>
		<SimulationCard sim={form && 'simulation' in form ? form.simulation : null} {t} {status} />
		<div class="grid gap-4 lg:grid-cols-[22rem_minmax(0,1fr)]">
			<div class="grid content-start gap-3 rounded-xl border bg-card p-4 animate-enter">
				<p class="text-xs text-muted-foreground">{t('des.dryRunHelp')}</p>
				<Label>
					{t('prod.sim.case')}
					<select class={selectClass} bind:value={script.caseId}>
						{#each data.cases as c (c.id)}<option value={c.id}>{c.description}</option>{/each}
					</select>
				</Label>
				<label class="flex items-center gap-2 text-sm"><input type="checkbox" bind:checked={script.firstVisit} />{t('des.firstVisit')}</label>
				<label class="flex items-center gap-2 text-sm"><input type="checkbox" bind:checked={script.expedited} />{t('des.expedited')}</label>
				{#each activitySteps as a (a)}
					{@const d = data.catalogue.activities.find((x) => x.code === a)}
					<Label>
						{d?.name[locale] ?? a}
						<select class={selectClass} value={script.activities[a] ?? ''} onchange={(e) => (script.activities = { ...script.activities, [a]: e.currentTarget.value })}>
							<option value="">{t('des.default')}</option>
							{#each d?.results ?? [] as r (r)}<option value={r}>{r}</option>{/each}
						</select>
					</Label>
				{/each}
				{#each steps.filter((s) => s.type === 'http') as s (s.id)}
					<Label>
						{t('des.httpStatusOf', { step: s.name ?? s.id })}
						<input class={inputClass} type="number" min="100" max="599" placeholder="200" onchange={(e) => (script.httpStatus = { ...script.httpStatus, [s.id]: Number(e.currentTarget.value) })} />
					</Label>
				{/each}
				<Label>
					{t('des.officerDecides')}
					<select class={selectClass} bind:value={script.humanOutcome}>
						{#each data.catalogue.outcomes as o (o)}<option value={o}>{t(`des.outcome.${o}`)}</option>{/each}
					</select>
				</Label>
				{#if tripEntry}
					<!-- ADR-041, O15: after the grant, follow a declared trip down the trip path. -->
					<Label>
						{t('des.tripDry')}
						<select class={selectClass} bind:value={script.tripMode}>
							<option value="">{t('des.tripDryNone')}</option>
							{#each ['air', 'sea', 'land'] as m (m)}<option value={m}>{t(`des.tripMode.${m}`)}</option>{/each}
						</select>
					</Label>
				{/if}
				<Button onclick={dryRun}><Play class="size-4" />{t('des.runDry')}</Button>
			</div>
			<div class="grid content-start gap-3">
				{#if result}
					<div class="flex flex-wrap items-center gap-3 animate-enter">
						<Badge variant={result.status === 'completed' ? 'success' : result.status === 'refused' ? 'secondary' : 'destructive'}>{t(`des.result.${result.status}`)}</Badge>
						<label class="flex items-center gap-2 text-sm"><input type="checkbox" bind:checked={showRun} />{t('des.showOnCanvas')}</label>
						<Button size="sm" variant="ghost" onclick={() => (tab = 'application')}>{t('des.tab.application')}</Button>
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
					<div class="rounded-xl border border-dashed p-6 text-center text-sm text-muted-foreground">{t('des.noDryRun')}</div>
				{/if}
			</div>
		</div>
	{:else}
		<div class="grid gap-2">
			<textarea class="h-[60vh] w-full rounded-xl border bg-card p-3 font-mono text-xs" aria-label={t('des.tab.json')} dir="ltr" bind:value={jsonText} readonly={!editable}></textarea>
			{#if editable}<Button class="justify-self-start" variant="outline" onclick={applyJson}>{t('des.applyJson')}</Button>{/if}
		</div>
	{/if}
</div>

<Dialog bind:open={submitOpen} title={t('des.submitTitle')} description={t('des.submitHelp')}>
	<form method="POST" action="?/submit" class="grid gap-4" use:enhance={() => async ({ update }) => { submitOpen = false; await update(); }}>
		<textarea name="changeNote" required minlength="3" maxlength="1000" class={cn(textareaClass, 'min-h-28')} aria-label={t('des.changeNote')} placeholder={t('des.changeNotePlaceholder')}></textarea>
		<Button type="submit"><Send class="size-4" />{t('prod.submit')}</Button>
	</form>
</Dialog>
<Dialog bind:open={returnOpen} title={t('prod.return')}>
	<form method="POST" action="?/return" class="grid gap-4" use:enhance={() => async ({ update }) => { returnOpen = false; await update(); }}>
		<textarea name="reason" required class={cn(textareaClass, 'min-h-24')} aria-label={t('common.reason')} placeholder={t('common.reason')}></textarea>
		<Button type="submit" variant="outline"><Undo2 class="size-4" />{t('prod.return')}</Button>
	</form>
</Dialog>
