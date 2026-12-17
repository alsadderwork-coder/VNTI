<script lang="ts">
	// Visual editor for the workflow of a product definition. The definition JSON stays the source of
	// truth: the designer reads the steps from it and writes every change back, so the JSON view, the
	// save action and the node's validation (ProductDefinition.Validate) see one document.
	import Button from '@vnti/ui/button.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import {
		ACTIVITIES,
		CHECKS,
		STEP_TYPES,
		addStep,
		layout,
		localProblems,
		moveStep,
		removeStep,
		renameStep,
		retype,
		summary,
		type Step,
		type StepType
	} from './workflow.js';

	let { definition = $bindable(''), t }: { definition: string; t: (key: string, params?: Record<string, string | number>) => string } = $props();

	const parsed = $derived.by(() => {
		try {
			const doc = JSON.parse(definition) as Record<string, unknown> & { workflow?: { steps?: Step[] } };
			return doc && typeof doc === 'object' ? { doc, steps: Array.isArray(doc.workflow?.steps) ? doc.workflow.steps : [] } : null;
		} catch {
			return null;
		}
	});
	const steps = $derived(parsed?.steps ?? []);
	const graph = $derived(layout(steps));
	const problems = $derived(localProblems(steps));
	let selectedId = $state<string | null>(null);
	let newType = $state<StepType>('activity');
	const selected = $derived(steps.find((s) => s.id === selectedId) ?? null);
	const others = $derived(steps.filter((s) => s.id !== selectedId).map((s) => s.id));

	function write(next: Step[]) {
		if (!parsed) return;
		const doc = { ...parsed.doc, workflow: { ...(parsed.doc.workflow ?? {}), steps: next } };
		definition = JSON.stringify(doc, null, 2);
	}

	const clone = (): Step[] => steps.map((s) => ({ ...s, branches: s.branches ? [...s.branches] : undefined }));

	function set(key: keyof Step, raw: string) {
		if (!selected) return;
		const all = clone();
		const step = all.find((s) => s.id === selected.id)!;
		const numeric = key === 'minutes' || key === 'timeoutMinutes';
		const value = raw.trim() === '' ? undefined : numeric ? Number(raw) : raw;
		(step as Record<string, unknown>)[key] = value;
		if (key === 'when' && value !== 'activityPassed') step.activity = undefined;
		if (key === 'timeoutMinutes' && value === undefined) step.onTimeout = undefined;
		write(all);
	}

	function toggleBranch(target: string, on: boolean) {
		if (!selected) return;
		const all = clone();
		const step = all.find((s) => s.id === selected.id)!;
		const branches = (step.branches ?? []).filter((b) => b !== target);
		step.branches = on ? [...branches, target] : branches;
		write(all);
	}

	function rename(raw: string) {
		if (!selected) return;
		const id = raw.trim();
		if (!id || id === selected.id || steps.some((s) => s.id === id)) return;
		write(renameStep(clone(), selected.id, id));
		selectedId = id;
	}

	function add() {
		const result = addStep(clone(), newType, selectedId);
		write(result.steps);
		selectedId = result.id;
	}

	function remove() {
		if (!selected) return;
		write(removeStep(clone(), selected.id));
		selectedId = null;
	}

	const typeLabel = (type: string) => t(`wf.type.${type}`);
	const fill: Record<string, string> = {
		activity: 'fill-sky-50 stroke-sky-400 dark:fill-sky-950',
		externalCheck: 'fill-sky-50 stroke-sky-400 dark:fill-sky-950',
		policy: 'fill-violet-50 stroke-violet-400 dark:fill-violet-950',
		branch: 'fill-amber-50 stroke-amber-400 dark:fill-amber-950',
		humanTask: 'fill-emerald-50 stroke-emerald-500 dark:fill-emerald-950',
		autoGrant: 'fill-emerald-50 stroke-emerald-500 dark:fill-emerald-950',
		timer: 'fill-slate-50 stroke-slate-400 dark:fill-slate-900',
		waitForEvent: 'fill-slate-50 stroke-slate-400 dark:fill-slate-900',
		parallel: 'fill-orange-50 stroke-orange-400 dark:fill-orange-950',
		end: 'fill-zinc-100 stroke-zinc-500 dark:fill-zinc-900'
	};
</script>

{#if !parsed}
	<p class="text-sm text-destructive">{t('wf.invalidJson')}</p>
{:else}
	<div class="grid gap-4 lg:grid-cols-[minmax(0,1fr)_20rem]">
		<div dir="ltr" class="overflow-auto rounded-lg border bg-card p-2">
			{#if steps.length === 0}
				<p class="p-4 text-sm text-muted-foreground">{t('wf.empty')}</p>
			{:else}
				<svg width={graph.width} height={graph.height} role="img" aria-label={t('wf.graph')}>
					<defs>
						<marker id="wf-arrow" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
							<path d="M0,0 L10,5 L0,10 z" class="fill-muted-foreground" />
						</marker>
					</defs>
					{#each graph.edges as e, i (i)}
						<path d={e.path} class="fill-none {e.broken ? 'stroke-destructive' : 'stroke-muted-foreground'}" stroke-width="1.4" stroke-dasharray={e.kind === 'timeout' ? '4 3' : undefined} marker-end="url(#wf-arrow)" />
						{#if e.kind !== 'next'}
							<text x={e.labelX} y={e.labelY} text-anchor="middle" class="fill-muted-foreground text-[10px]">{t(`wf.edge.${e.kind}`)}</text>
						{/if}
					{/each}
					{#each graph.nodes as n (n.step.id)}
						{@const line = `${typeLabel(n.step.type)}${summary(n.step) ? `: ${summary(n.step)}` : ''}`}
						<g
							role="button"
							tabindex="0"
							class="cursor-pointer"
							onclick={() => (selectedId = n.step.id)}
							onkeydown={(ev) => (ev.key === 'Enter' || ev.key === ' ') && (selectedId = n.step.id)}
						>
							<rect x={n.x} y={n.y} width={graph.nodeWidth} height={graph.nodeHeight} rx={n.step.type === 'branch' ? 2 : 8} class={fill[n.step.type] ?? 'fill-background stroke-destructive'} stroke-width={n.step.id === selectedId ? 3 : 1.4} />
							{#if n.first}<circle cx={n.x + 8} cy={n.y + 8} r="4" class="fill-primary" />{/if}
							<text x={n.x + graph.nodeWidth / 2} y={n.y + 19} text-anchor="middle" class="fill-foreground font-mono text-[12px] font-semibold">{n.step.id}</text>
							<title>{line}</title>
							<text x={n.x + graph.nodeWidth / 2} y={n.y + 36} text-anchor="middle" class="fill-muted-foreground text-[10px]">{line.length > 30 ? `${line.slice(0, 29)}…` : line}</text>
						</g>
					{/each}
				</svg>
			{/if}
		</div>

		<div class="grid content-start gap-3 text-sm">
			<div class="flex gap-2">
				<Select bind:value={newType} aria-label={t('wf.newType')}>
					{#each STEP_TYPES.filter((x) => x !== 'externalCheck') as type (type)}<option value={type}>{typeLabel(type)}</option>{/each}
				</Select>
				<Button type="button" size="sm" variant="outline" onclick={add}>{selected ? t('wf.addAfter') : t('wf.add')}</Button>
			</div>

			{#if selected}
				{#key selected.id}
					<div class="grid gap-2 rounded-md border p-3">
						<Label>{t('wf.id')}<Input value={selected.id} onchange={(e) => rename(e.currentTarget.value)} class="font-mono" /></Label>
						<Label
							>{t('wf.typeLabel')}
							<Select value={selected.type} onchange={(e) => write(retype(clone(), selected.id, e.currentTarget.value as StepType))}>
								{#each STEP_TYPES as type (type)}<option value={type}>{typeLabel(type)}</option>{/each}
							</Select>
						</Label>

						{#if selected.type === 'externalCheck'}
							<Label>{t('wf.check')}<Select value={selected.check ?? ''} onchange={(e) => set('check', e.currentTarget.value)}>{#each CHECKS as c (c)}<option value={c}>{t(`wf.activity.${c}`)}</option>{/each}</Select></Label>
						{/if}
						{#if selected.type === 'activity' || (selected.type === 'branch' && selected.when === 'activityPassed')}
							<Label
								>{t('wf.activityLabel')}
								<Select value={selected.activity ?? ''} onchange={(e) => set('activity', e.currentTarget.value)}>
									<option value=""></option>
									{#each ACTIVITIES as a (a)}<option value={a}>{t(`wf.activity.${a}`)}</option>{/each}
								</Select>
							</Label>
						{/if}
						{#if selected.type === 'branch'}
							<Label
								>{t('wf.when')}
								<Select value={selected.when ?? ''} onchange={(e) => set('when', e.currentTarget.value)}>
									<option value="allSatisfied">{t('wf.when.allSatisfied')}</option>
									<option value="activityPassed">{t('wf.when.activityPassed')}</option>
									<option value="firstVisit">{t('wf.when.firstVisit')}</option>
								</Select>
							</Label>
						{/if}
						{#if selected.type === 'humanTask'}
							<Label>{t('wf.role')}<Input value={selected.role ?? ''} list="wf-roles" onchange={(e) => set('role', e.currentTarget.value)} /></Label>
							<datalist id="wf-roles"><option value="officer"></option><option value="supervisor"></option></datalist>
						{/if}
						{#if selected.type === 'timer'}
							<Label>{t('wf.minutes')}<Input type="number" min="1" max="525600" value={selected.minutes ?? ''} onchange={(e) => set('minutes', e.currentTarget.value)} /></Label>
						{/if}
						{#if selected.type === 'waitForEvent'}
							<Label>{t('wf.event')}<Input value={selected.event ?? ''} pattern="[a-zA-Z][a-zA-Z0-9]{'{0,63}'}" onchange={(e) => set('event', e.currentTarget.value)} /></Label>
							<Label>{t('wf.timeout')}<Input type="number" min="1" max="525600" value={selected.timeoutMinutes ?? ''} onchange={(e) => set('timeoutMinutes', e.currentTarget.value)} /></Label>
						{/if}

						{#snippet target(key: 'next' | 'then' | 'else' | 'onTimeout' | 'join', label: string)}
							<Label
								>{label}
								<Select value={selected?.[key] ?? ''} onchange={(e) => set(key, e.currentTarget.value)}>
									<option value=""></option>
									{#each others as id (id)}<option value={id}>{id}</option>{/each}
								</Select>
							</Label>
						{/snippet}
						{#if selected.type === 'branch'}
							{@render target('then', t('wf.then'))}
							{@render target('else', t('wf.else'))}
						{:else if selected.type === 'parallel'}
							<fieldset class="grid gap-1">
								<legend class="font-medium">{t('wf.branches')}</legend>
								{#each others as id (id)}
									<label class="flex items-center gap-2"><input type="checkbox" checked={selected.branches?.includes(id) ?? false} onchange={(e) => toggleBranch(id, e.currentTarget.checked)} /><span class="font-mono">{id}</span></label>
								{/each}
							</fieldset>
							{@render target('join', t('wf.join'))}
						{:else if selected.type !== 'end'}
							{@render target('next', t('wf.next'))}
							{#if selected.type === 'waitForEvent' && selected.timeoutMinutes}
								{@render target('onTimeout', t('wf.onTimeout'))}
							{/if}
						{/if}

						<p class="text-xs text-muted-foreground">{t(`wf.help.${selected.type}`)}</p>
						<div class="flex flex-wrap gap-2">
							<Button type="button" size="sm" variant="ghost" onclick={() => write(moveStep(clone(), selected.id, -1))}>{t('wf.up')}</Button>
							<Button type="button" size="sm" variant="ghost" onclick={() => write(moveStep(clone(), selected.id, 1))}>{t('wf.down')}</Button>
							<Button type="button" size="sm" variant="destructive" onclick={remove}>{t('wf.remove')}</Button>
						</div>
					</div>
				{/key}
			{:else}
				<p class="text-xs text-muted-foreground">{t('wf.select')}</p>
			{/if}

			{#if problems.length}
				<div class="grid gap-1">
					{#each problems as p (p.key + p.step)}<div><Badge variant="warning">{p.step}</Badge> {t(`wf.problem.${p.key}`, { target: p.target ?? '' })}</div>{/each}
				</div>
			{/if}
			<p class="text-xs text-muted-foreground">{t('wf.serverValidates')}</p>
		</div>
	</div>
{/if}
