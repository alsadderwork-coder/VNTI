<script lang="ts">
	import { inputClass } from '@vnti/ui/input.svelte';
	import { textareaClass } from '@vnti/ui/textarea.svelte';
	import { cn } from '@vnti/ui/utils';
	import Label from '@vnti/ui/label.svelte';
	import { Plus, X, Trash2, TriangleAlert } from '@lucide/svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import ConditionBuilder from './ConditionBuilder.svelte';
	import type { Step, HumanOutcome } from '#lib/workflow.js';
	import type { BlockView, Catalogue, Connection, Issue } from './types.js';
	import { icons } from './types.js';

	/** Right-hand panel of the designer: every setting of the selected step, by its type (ADR-038 C3-C7). */
	let {
		step = $bindable(),
		steps,
		catalogue,
		connections,
		blocks,
		issues,
		locale,
		t,
		readonly,
		onrename,
		onremove
	}: {
		step: Step;
		steps: Step[];
		catalogue: Catalogue;
		connections: Connection[];
		blocks: BlockView[];
		issues: Issue[];
		locale: 'en' | 'ar';
		t: (key: string, params?: Record<string, string | number>) => string;
		readonly: boolean;
		onrename: (from: string, to: string) => void;
		onremove: () => void;
	} = $props();

	const type = $derived(catalogue.stepTypes.find((s) => s.code === step.type));
	const Icon = $derived(icons[type?.icon ?? 'activity'] ?? icons.activity);
	const others = $derived(steps.filter((s) => s.id !== step.id));
	const conditionFacts = $derived(catalogue.facts);
	const sendable = $derived(catalogue.facts.filter((f) => catalogue.sendableFacts.includes(f.field) || f.field.startsWith('activity.') || f.field.startsWith('finding.') || f.field.startsWith('http.') || f.field.startsWith('info.')));
	// ADR-071: personal data and answers go only to a connection approved for personal data.
	const personal = $derived([...(catalogue.personalFacts ?? []), ...catalogue.facts.filter((f) => f.field.startsWith('answer.'))]);
	const blockCodes = $derived([...new Set(blocks.filter((b) => b.status === 'Published').map((b) => b.code))]);
	const versionsOf = (code: string) => blocks.filter((b) => b.code === code && b.status === 'Published').map((b) => b.versionNumber);
	const field = inputClass;

	let idDraft = $state('');
	$effect(() => {
		idDraft = step.id;
	});

	let inlineError = $state('');
	function makeOneOff() {
		const source = blocks.find((b) => b.code === step.block && b.versionNumber === step.blockVersion);
		if (source) step = { ...step, inline: structuredClone($state.snapshot(source.steps)) as Step[] };
	}
	function setInline(text: string) {
		try {
			const parsed = JSON.parse(text);
			if (!Array.isArray(parsed)) throw new Error('not a list');
			step = { ...step, inline: parsed as Step[] };
			inlineError = '';
		} catch {
			inlineError = t('des.inlineInvalid');
		}
	}

	function set<K extends keyof Step>(key: K, value: Step[K]) {
		step = { ...step, [key]: value };
	}
	function outcomes(): HumanOutcome[] {
		return step.outcomes ?? [];
	}
	function toggleOutcome(outcome: HumanOutcome['outcome'], on: boolean) {
		const list = outcomes().filter((o) => o.outcome !== outcome);
		set('outcomes', on ? [...list, { outcome }] : list);
	}
</script>

{#snippet target(label: string, value: string | undefined, onchange: (v: string) => void)}
	<Label>
		{label}
		<select class={field} disabled={readonly} value={value ?? ''} onchange={(e) => onchange(e.currentTarget.value)}>
			<option value="">{t('des.none')}</option>
			{#each others as s (s.id)}<option value={s.id}>{s.name ? `${s.name} (${s.id})` : s.id}</option>{/each}
		</select>
	</Label>
{/snippet}

<div class="grid gap-4 animate-slide-in">
	<div class="flex items-start gap-3">
		<span class="flex size-10 shrink-0 items-center justify-center rounded-xl bg-primary/10 text-primary"><Icon class="size-5" /></span>
		<div class="min-w-0">
			<div class="text-sm font-semibold">{type?.name[locale] ?? step.type}</div>
			<p class="text-xs text-muted-foreground">{type?.description[locale] ?? ''}</p>
		</div>
	</div>

	{#if issues.length}
		<div class="grid gap-1 rounded-lg border border-destructive/40 bg-destructive/5 p-2 text-xs text-destructive">
			{#each issues as issue (issue.message)}<div class="flex gap-1.5"><TriangleAlert class="mt-0.5 size-3.5 shrink-0" />{issue.message}</div>{/each}
		</div>
	{/if}

	<div class="grid gap-3">
		<Label>
			{t('des.name')}
			<input class={field} disabled={readonly} value={step.name ?? ''} onchange={(e) => set('name', e.currentTarget.value || undefined)} />
		</Label>
		<Label>
			{t('wf.id')}
			<input class={cn(field, 'font-mono')} disabled={readonly} bind:value={idDraft} onchange={() => idDraft && idDraft !== step.id && onrename(step.id, idDraft)} />
		</Label>
		<Label>
			{t('des.description')}
			<textarea class={textareaClass} disabled={readonly} value={step.description ?? ''} onchange={(e) => set('description', e.currentTarget.value || undefined)}></textarea>
		</Label>
	</div>

	{#if step.type === 'activity'}
		<Label>
			{t('wf.activityLabel')}
			<select class={field} disabled={readonly} value={step.activity} onchange={(e) => set('activity', e.currentTarget.value)}>
				<optgroup label={t('act.builtIn')}>
					{#each catalogue.activities.filter((a) => a.code !== 'requestInformation' || step.activity === 'requestInformation') as a (a.code)}<option value={a.code}>{a.name[locale]}</option>{/each}
				</optgroup>
				{#if catalogue.countryActivities?.length}
					<optgroup label={t('act.countryActivities')}>
						{#each catalogue.countryActivities as a (a.code)}<option value={a.code}>{a.name[locale]} ({t(`act.cat.${a.category}`)}, v{a.version})</option>{/each}
					</optgroup>
				{/if}
			</select>
			<span class="font-normal text-muted-foreground">{(catalogue.activities.find((a) => a.code === step.activity) ?? catalogue.countryActivities?.find((a) => a.code === step.activity))?.description?.[locale] ?? ''}</span>
		</Label>
		{#if step.activity === 'riskAssessment'}
			<!-- ADR-069: which of the country's risk matrices this step runs; the version is pinned when the service is submitted. -->
			<Label>
				{t('des.riskMatrix')}
				<select class={field} disabled={readonly} value={step.riskMatrix ?? ''} onchange={(e) => (step = { ...step, riskMatrix: e.currentTarget.value || null, riskMatrixVersion: null })}>
					<option value="">{t('des.riskMatrixDefault')}</option>
					{#each catalogue.riskMatrices ?? [] as m (m.code)}<option value={m.code}>{m.name[locale] || m.name.en || m.code} ({m.code}, v{m.version})</option>{/each}
					{#if step.riskMatrix && !(catalogue.riskMatrices ?? []).some((m) => m.code === step.riskMatrix)}<option value={step.riskMatrix}>{step.riskMatrix} ({t('des.riskMatrixMissing')})</option>{/if}
				</select>
				<span class="font-normal text-muted-foreground">{step.riskMatrixVersion ? t('des.riskMatrixPinned', { version: step.riskMatrixVersion }) : t('des.riskMatrixHelp')}</span>
			</Label>
		{/if}
	{:else if step.type === 'externalCheck'}
		<Label>
			{t('wf.check')}
			<select class={field} disabled={readonly} value={step.check} onchange={(e) => set('check', e.currentTarget.value)}>
				<option value="screening">screening</option><option value="sltd">sltd</option>
			</select>
		</Label>
	{:else if step.type === 'branch'}
		<div class="grid gap-2">
			<div class="text-xs font-medium">{t('des.cases')}</div>
			<p class="text-xs text-muted-foreground">{t('des.casesHelp')}</p>
			{#if !step.cases?.length && step.when}
				<div class="rounded-md bg-muted p-2 text-xs">{t('des.legacyBranch', { when: t(`wf.when.${step.when}`) })}</div>
			{/if}
			{#each step.cases ?? [] as c, i (i)}
				<div class="grid gap-2 rounded-lg border p-2.5 animate-pop">
					<div class="flex items-center gap-2">
						<Badge variant="secondary">{i + 1}</Badge>
						<input class={cn(field, 'h-7')} placeholder={t('des.caseLabel')} disabled={readonly} value={c.label} onchange={(e) => set('cases', step.cases!.map((x, j) => (j === i ? { ...x, label: e.currentTarget.value } : x)))} />
						{#if !readonly}<button type="button" class="text-muted-foreground hover:text-destructive" aria-label={t('des.removeCase')} onclick={() => set('cases', step.cases!.filter((_, j) => j !== i))}><X class="size-4" /></button>{/if}
					</div>
					<ConditionBuilder bind:group={step.cases![i].condition} facts={conditionFacts} operators={catalogue.operators} {locale} {t} {readonly} />
					{@render target(t('des.then'), c.next, (v) => set('cases', step.cases!.map((x, j) => (j === i ? { ...x, next: v } : x))))}
				</div>
			{/each}
			{#if !readonly && (step.cases?.length ?? 0) < 10}
				<Button
					size="sm"
					variant="outline"
					onclick={() => {
						const legacy = !step.cases?.length;
						step = {
							...step,
							when: legacy ? undefined : step.when,
							then: legacy ? undefined : step.then,
							else: step.else ?? step.then,
							cases: [...(step.cases ?? []), { label: t('des.caseN', { n: (step.cases?.length ?? 0) + 1 }), condition: { combine: 'and', rules: [] }, next: step.then ?? step.else ?? '' }]
						};
					}}><Plus class="size-3.5" />{t('des.addCase')}</Button>
			{/if}
			{#if !step.cases?.length}
				{@render target(t('wf.then'), step.then, (v) => set('then', v))}
			{/if}
			{@render target(t('des.otherwise'), step.else, (v) => set('else', v))}
		</div>
	{:else if step.type === 'autoGrant'}
		<div class="grid gap-2">
			<p class="text-xs text-muted-foreground">{t('des.autoGrantElseHelp')}</p>
			{@render target(t('des.autoGrantElse'), step.else, (v) => set('else', v))}
		</div>
	{:else if step.type === 'humanTask'}
		<Label>
			{t('wf.role')}
			<input class={field} list="designer-roles" disabled={readonly} value={step.role ?? ''} onchange={(e) => set('role', e.currentTarget.value)} />
			<datalist id="designer-roles"><option value="officer"></option><option value="supervisor"></option></datalist>
		</Label>
		<Label>
			{t('des.dueHours')}
			<input class={field} type="number" min="1" max="8760" disabled={readonly} value={step.dueHours ?? ''} onchange={(e) => set('dueHours', e.currentTarget.value ? Number(e.currentTarget.value) : undefined)} />
			<span class="font-normal text-muted-foreground">{t('des.dueHoursHelp')}</span>
		</Label>
		<div class="grid gap-2">
			<div class="text-xs font-medium">{t('des.outcomes')}</div>
			<p class="text-xs text-muted-foreground">{t('des.outcomesHelp')}</p>
			{#each catalogue.outcomes as o (o)}
				{@const current = outcomes().find((x) => x.outcome === o)}
				{@const all = !step.outcomes?.length}
				<div class="grid gap-2 rounded-lg border p-2">
					<label class="flex items-center gap-2 text-sm">
						<input type="checkbox" disabled={readonly} checked={all || !!current} onchange={(e) => (all ? set('outcomes', catalogue.outcomes.filter((x) => x !== o || e.currentTarget.checked).map((x) => ({ outcome: x as HumanOutcome['outcome'] }))) : toggleOutcome(o as HumanOutcome['outcome'], e.currentTarget.checked))} />
						{t(`des.outcome.${o}`)}
					</label>
					{#if current && !readonly}
						{#if current.when}
							<ConditionBuilder bind:group={step.outcomes![outcomes().indexOf(current)].when!} facts={conditionFacts} operators={catalogue.operators} {locale} {t} {readonly} onremove={() => set('outcomes', outcomes().map((x) => (x === current ? { outcome: x.outcome } : x)))} />
						{:else}
							<button type="button" class="justify-self-start text-xs font-medium text-primary hover:underline" onclick={() => set('outcomes', outcomes().map((x) => (x === current ? { ...x, when: { combine: 'and', rules: [] } } : x)))}>{t('des.onlyWhen')}</button>
						{/if}
					{/if}
				</div>
			{/each}
		</div>
	{:else if step.type === 'timer'}
		<Label>{t('wf.minutes')}<input class={field} type="number" min="1" disabled={readonly} value={step.minutes ?? ''} onchange={(e) => set('minutes', Number(e.currentTarget.value))} /></Label>
	{:else if step.type === 'waitForEvent'}
		<Label>{t('wf.event')}<input class={field} disabled={readonly} value={step.event ?? ''} onchange={(e) => set('event', e.currentTarget.value)} /></Label>
		<Label>{t('wf.timeout')}<input class={field} type="number" min="1" disabled={readonly} value={step.timeoutMinutes ?? ''} onchange={(e) => set('timeoutMinutes', e.currentTarget.value ? Number(e.currentTarget.value) : undefined)} /></Label>
		{#if step.timeoutMinutes}{@render target(t('wf.onTimeout'), step.onTimeout, (v) => set('onTimeout', v))}{/if}
	{:else if step.type === 'parallel'}
		<div class="grid gap-1 text-xs font-medium">
			{t('wf.branches')}
			{#each others as s (s.id)}
				<label class="flex items-center gap-2 font-normal"><input type="checkbox" disabled={readonly} checked={step.branches?.includes(s.id)} onchange={(e) => set('branches', e.currentTarget.checked ? [...(step.branches ?? []), s.id] : (step.branches ?? []).filter((b) => b !== s.id))} />{s.name ?? s.id}</label>
			{/each}
		</div>
		{@render target(t('wf.join'), step.join, (v) => set('join', v))}
	{:else if step.type === 'http' && step.http}
		{@const http = step.http}
		{@const chosen = connections.find((c) => c.name === http.connection)}
		<div class="grid gap-2">
			<Label>
				{t('des.connection')}
				<select class={field} disabled={readonly} value={http.connection} onchange={(e) => set('http', { ...http, connection: e.currentTarget.value })}>
					<option value="">{t('des.none')}</option>
					{#each connections as c (c.name)}<option value={c.name}>{c.name} ({c.host})</option>{/each}
				</select>
			</Label>
			{#if chosen}
				<div class="flex flex-wrap gap-1.5 text-xs">
					<Badge variant={chosen.allowed ? 'success' : 'destructive'}>{chosen.allowed ? t('des.hostAllowed') : t('des.hostBlocked')}</Badge>
					<Badge variant="secondary">{chosen.secretConfigured ? t('des.secretConfigured') : t('des.noSecret')}</Badge>
				</div>
				{#if chosen.problem}<p class="text-xs text-destructive">{chosen.problem}</p>{/if}
			{:else if !connections.length}
				<p class="text-xs text-muted-foreground">{t('des.noConnections')}</p>
			{/if}
			<div class="grid grid-cols-[6rem_minmax(0,1fr)] gap-2">
				<select class={field} aria-label={t('des.method')} disabled={readonly} value={http.method} onchange={(e) => set('http', { ...http, method: e.currentTarget.value as 'GET' | 'POST' | 'PUT' })}>
					{#each catalogue.httpMethods as m (m)}<option value={m}>{m}</option>{/each}
				</select>
				<input class={cn(field, 'font-mono')} aria-label={t('des.path')} placeholder="/v1/check" disabled={readonly} value={http.path} onchange={(e) => set('http', { ...http, path: e.currentTarget.value })} />
			</div>
			<div class="text-xs font-medium">{t('des.body')}</div>
			<p class="text-xs text-muted-foreground">{t('des.bodyHelp')}</p>
			{#if (http.body ?? []).some((b) => personal.some((p) => p.field === b.fact))}<p class="text-xs text-amber-700 dark:text-amber-400">{t('des.personalDataHelp')}</p>{/if}
			{#each http.body ?? [] as b, i (i)}
				<div class="grid grid-cols-[1fr_1.4fr_auto] gap-1.5">
					<input class={cn(field, 'h-7 font-mono text-xs')} aria-label={t('des.fieldName')} disabled={readonly} value={b.name} onchange={(e) => set('http', { ...http, body: http.body!.map((x, j) => (j === i ? { ...x, name: e.currentTarget.value } : x)) })} />
					<select class={cn(field, 'h-7 text-xs')} aria-label={t('des.fact')} disabled={readonly} value={b.fact} onchange={(e) => set('http', { ...http, body: http.body!.map((x, j) => (j === i ? { ...x, fact: e.currentTarget.value } : x)) })}>
						{#each ['application.number', 'application.productCode', 'application.productVersion'] as f (f)}<option value={f}>{f}</option>{/each}
						{#each sendable as f (f.field)}<option value={f.field}>{f.name[locale]}</option>{/each}
						{#if personal.length}
							<optgroup label={t('des.personalData')}>
								{#each personal as f (f.field)}<option value={f.field}>{f.name[locale]}</option>{/each}
							</optgroup>
						{/if}
					</select>
					{#if !readonly}<button type="button" class="text-muted-foreground hover:text-destructive" aria-label={t('des.remove')} onclick={() => set('http', { ...http, body: http.body!.filter((_, j) => j !== i) })}><X class="size-3.5" /></button>{/if}
				</div>
			{/each}
			{#if !readonly}<button type="button" class="inline-flex items-center gap-1 justify-self-start text-xs font-medium text-primary hover:underline" onclick={() => set('http', { ...http, body: [...(http.body ?? []), { name: 'field', fact: 'application.number' }] })}><Plus class="size-3" />{t('des.addField')}</button>{/if}
			<div class="text-xs font-medium">{t('des.outputs')}</div>
			<p class="text-xs text-muted-foreground">{t('des.outputsHelp', { step: step.id })}</p>
			{#each http.outputs ?? [] as o, i (i)}
				<div class="grid grid-cols-[1fr_1.4fr_auto] gap-1.5">
					<input class={cn(field, 'h-7 font-mono text-xs')} aria-label={t('des.outputName')} disabled={readonly} value={o.name} onchange={(e) => set('http', { ...http, outputs: http.outputs!.map((x, j) => (j === i ? { ...x, name: e.currentTarget.value } : x)) })} />
					<input class={cn(field, 'h-7 font-mono text-xs')} aria-label={t('des.pointer')} placeholder="/result/status" disabled={readonly} value={o.path} onchange={(e) => set('http', { ...http, outputs: http.outputs!.map((x, j) => (j === i ? { ...x, path: e.currentTarget.value } : x)) })} />
					{#if !readonly}<button type="button" class="text-muted-foreground hover:text-destructive" aria-label={t('des.remove')} onclick={() => set('http', { ...http, outputs: http.outputs!.filter((_, j) => j !== i) })}><X class="size-3.5" /></button>{/if}
				</div>
			{/each}
			{#if !readonly}<button type="button" class="inline-flex items-center gap-1 justify-self-start text-xs font-medium text-primary hover:underline" onclick={() => set('http', { ...http, outputs: [...(http.outputs ?? []), { name: 'result', path: '/result' }] })}><Plus class="size-3" />{t('des.addOutput')}</button>{/if}
			<Label>
				{t('des.successCodes')}
				<input class={cn(field, 'font-mono')} placeholder="200, 201" disabled={readonly} value={(http.successCodes ?? []).join(', ')} onchange={(e) => set('http', { ...http, successCodes: e.currentTarget.value.split(',').map((v) => Number(v.trim())).filter((n) => n >= 100 && n < 600) })} />
			</Label>
		</div>
	{:else if step.type === 'notification'}
		<Label>
			{t('des.message')}
			<textarea class={cn(textareaClass, 'min-h-24')} maxlength="500" disabled={readonly} value={step.notification?.message ?? ''} onchange={(e) => set('notification', { ...step.notification, message: e.currentTarget.value })}></textarea>
			<span class="font-normal text-muted-foreground">{t('des.messageHelp')}</span>
		</Label>
		<Label>
			{t('des.recipients')}
			<select class={field} disabled={readonly} value={step.notification?.recipients ?? 'traveller'} onchange={(e) => set('notification', { message: step.notification?.message ?? '', ...step.notification, recipients: e.currentTarget.value })}>
				{#each ['traveller', 'officers', 'both'] as r (r)}<option value={r}>{t(`des.recipients.${r}`)}</option>{/each}
			</select>
		</Label>
		{#if (step.notification?.recipients ?? 'traveller') !== 'traveller'}
			<Label>
				{t('des.officerRole')}<span class="text-destructive">*</span>
				<input class={cn(field, 'font-mono')} placeholder="supervisor" disabled={readonly} value={step.notification?.officerRole ?? ''} onchange={(e) => set('notification', { message: step.notification?.message ?? '', ...step.notification, officerRole: e.currentTarget.value.trim() })} />
				<span class="font-normal text-muted-foreground">{t('des.officerRoleHelp')}</span>
			</Label>
		{/if}
	{:else if step.type === 'block'}
		<Label>
			{t('des.block')}
			<select class={field} disabled={readonly} value={step.block ?? ''} onchange={(e) => step = { ...step, block: e.currentTarget.value, blockVersion: Math.max(...versionsOf(e.currentTarget.value)) }}>
				<option value="">{t('des.none')}</option>
				{#each blockCodes as code (code)}<option value={code}>{blocks.find((b) => b.code === code)?.name ?? code} ({code})</option>{/each}
			</select>
		</Label>
		{#if step.block}
			<Label>
				{t('des.blockVersion')}
				<select class={field} disabled={readonly} value={String(step.blockVersion ?? '')} onchange={(e) => set('blockVersion', Number(e.currentTarget.value))}>
					{#each versionsOf(step.block) as v (v)}<option value={String(v)}>v{v}</option>{/each}
				</select>
				<span class="font-normal text-muted-foreground">{t('des.blockHelp')}</span>
			</Label>
		{/if}
		{#if step.inline?.length}
			<Label>
				{t('des.inlineSteps')}
				<textarea class={cn(textareaClass, 'min-h-48 font-mono text-xs')} disabled={readonly} value={JSON.stringify(step.inline, null, 2)} onchange={(e) => setInline(e.currentTarget.value)}></textarea>
				<span class="font-normal text-muted-foreground">{t('des.inlineHelp')}</span>
				{#if inlineError}<span class="font-normal text-destructive">{inlineError}</span>{/if}
			</Label>
			{#if !readonly}<Button size="sm" variant="outline" onclick={() => { step = { ...step, inline: null }; inlineError = ''; }}>{t('des.inlineDrop')}</Button>{/if}
		{:else if step.block && step.blockVersion && !readonly}
			<Button size="sm" variant="outline" onclick={makeOneOff}>{t('des.inlineMake')}</Button>
			<span class="text-xs text-muted-foreground">{t('des.inlineMakeHelp')}</span>
		{/if}
	{/if}

	{#if !['branch', 'parallel', 'end'].includes(step.type)}
		{@render target(t('wf.next'), step.next, (v) => set('next', v))}
	{/if}

	{#if !readonly}
		<Button variant="ghost" size="sm" class="justify-self-start text-destructive hover:bg-destructive/10" onclick={onremove}><Trash2 class="size-3.5" />{t('wf.remove')}</Button>
	{/if}
</div>
