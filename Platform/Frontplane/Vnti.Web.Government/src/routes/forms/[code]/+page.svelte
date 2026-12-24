<script lang="ts">
	import EditorHeader from '#lib/EditorHeader.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Card from '@vnti/ui/card.svelte';
	import Tabs from '@vnti/ui/tabs.svelte';
	import { inputClass } from '@vnti/ui/input.svelte';
	import { selectClass } from '@vnti/ui/select.svelte';
	import { textareaClass } from '@vnti/ui/textarea.svelte';
	import { cn } from '@vnti/ui/utils';
	import ApplicantFormView, { controlsOf, type FormColumn, type FormControl, type FormControlKind, type FormLayout, type FormRow } from '@vnti/ui/applicant-form.svelte';
	import { COMMON_LANGUAGES, dirOf, languageName, pick, type LocalText } from '@vnti/ui/content-languages';
	import { untrack } from 'svelte';
	import { enhance } from '@vnti/ui/enhance';
	import { page } from '$app/state';
	import { beforeNavigate } from '$app/navigation';
	import { toast } from 'svelte-sonner';
	import {
		FormInput, Save, Heading, Type, AlignLeft, ToggleRight, CalendarDays, ListChecks, Plus, Trash2, ChevronUp, ChevronDown, GripVertical, Rows3, Eye, PencilRuler, Languages, Star, X, Columns3
	} from '@lucide/svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t } = $derived(i18n(page.data.locale));
	const uiLocale = $derived(page.data.locale as string);
	const lname = (l: string) => languageName(l, uiLocale);
	const isNew = untrack(() => data.form === null);

	// ADR-059: AMAN's form designer, with labels in any number of languages instead of a label and one translation.
	const KINDS: { kind: FormControlKind; icon: typeof Heading }[] = [
		{ kind: 'heading', icon: Heading },
		{ kind: 'textbox', icon: Type },
		{ kind: 'textarea', icon: AlignLeft },
		{ kind: 'toggle', icon: ToggleRight },
		{ kind: 'datepicker', icon: CalendarDays },
		{ kind: 'comboList', icon: ListChecks }
	];
	const MAX_DEPTH = 2;
	const uid = (p: string) => `${p}${Math.random().toString(36).slice(2, 8)}`;
	const column = (): FormColumn => ({ id: uid('c'), controls: [], rows: [] });
	const row = (count = 1): FormRow => ({ id: uid('r'), columnCount: count, columns: Array.from({ length: count }, column) });

	let code = $state(untrack(() => data.form?.code ?? ''));
	let name = $state<LocalText>(untrack(() => ({ ...(data.form?.name ?? {}) })));
	let description = $state(untrack(() => data.form?.description ?? ''));
	let layout = $state<FormLayout>(untrack(() => (data.form ? structuredClone(data.form.layout) : { rows: [row(1)] })));
	let languages = $state<string[]>(untrack(() => {
		const found = new Set<string>(Object.keys(data.form?.name ?? {}));
		controlsOf(data.form?.layout).forEach((c) => (Object.keys(c.label ?? {}).forEach((l) => found.add(l)), Object.keys(c.hint ?? {}).forEach((l) => found.add(l))));
		const list = [...found];
		return list.length ? (list.includes('en') ? ['en', ...list.filter((l) => l !== 'en')] : list) : ['en', 'ar'];
	}));
	const main = $derived(languages[0]);
	let active = $state(untrack(() => languages[0]));
	let adding = $state('');
	let selectedId = $state<string | null>(null);
	let targetColumn = $state<string | null>(null);
	let tab = $state('design');
	let dirty = $state(false);
	let previewLanguage = $state(untrack(() => languages[0]));
	let dragging = $state<{ kind?: FormControlKind; id?: string } | null>(null);
	let overColumn = $state<string | null>(null);
	const touch = () => (dirty = true);

	const allControls = $derived(controlsOf(layout));
	const selected = $derived(allControls.find((c) => c.id === selectedId) ?? null);
	const lookupNames = $derived(Object.keys(data.lookups ?? {}).sort());
	const payload = $derived(JSON.stringify({ name: $state.snapshot(name), description: description.trim() || null, layout: $state.snapshot(layout), version: data.form?.version ?? null, language: main }));

	beforeNavigate((nav) => {
		if (dirty && nav.type !== 'form' && !confirm(t('frm.leave'))) nav.cancel();
	});

	$effect(() => {
		if (form?.error) toast.error(form.error);
	});

	/** Every column with the rows that hold it, to find, move and delete. */
	function columns(rows: FormRow[] = layout.rows, depth = 1, out: { column: FormColumn; depth: number }[] = []) {
		for (const r of rows) for (const c of r.columns) (out.push({ column: c, depth }), columns(c.rows ?? [], depth + 1, out));
		return out;
	}
	const findColumn = (id: string | null) => (id ? columns().find((x) => x.column.id === id)?.column : undefined);
	const ownerOf = (controlId: string) => columns().find((x) => x.column.controls.some((c) => c.id === controlId))?.column;

	function newControl(kind: FormControlKind): FormControl {
		const taken = new Set(allControls.map((c) => c.id));
		let n = 1;
		while (taken.has(`${kind === 'comboList' ? 'list' : kind}-${n}`)) n++;
		return { id: `${kind === 'comboList' ? 'list' : kind}-${n}`, kind, label: {}, hint: {}, required: false, lookup: kind === 'comboList' ? (lookupNames[0] ?? '') : null };
	}

	function addControl(kind: FormControlKind, columnId?: string | null, index?: number) {
		const target = findColumn(columnId ?? targetColumn) ?? findColumn(layout.rows.at(-1)?.columns[0]?.id ?? null);
		if (!target) return;
		const control = newControl(kind);
		target.controls.splice(index ?? target.controls.length, 0, control);
		selectedId = control.id;
		targetColumn = target.id;
		touch();
	}

	function moveControlTo(id: string, columnId: string, index?: number) {
		const from = ownerOf(id);
		const to = findColumn(columnId);
		if (!from || !to) return;
		const at = from.controls.findIndex((c) => c.id === id);
		const [control] = from.controls.splice(at, 1);
		const insert = index === undefined ? to.controls.length : from === to && index > at ? index - 1 : index;
		to.controls.splice(insert, 0, control);
		touch();
	}

	function shift<T>(list: T[], i: number, by: number) {
		const j = i + by;
		if (j < 0 || j >= list.length) return;
		[list[i], list[j]] = [list[j], list[i]];
		touch();
	}

	function removeControl(id: string) {
		const owner = ownerOf(id);
		if (!owner) return;
		owner.controls = owner.controls.filter((c) => c.id !== id);
		if (selectedId === id) selectedId = null;
		touch();
	}

	function setColumns(r: FormRow, count: number) {
		if (count < r.columns.length) {
			// Controls of removed columns move to the last kept column, so nothing is lost.
			const kept = r.columns.slice(0, count);
			for (const gone of r.columns.slice(count)) (kept[count - 1].controls.push(...gone.controls), (kept[count - 1].rows = [...(kept[count - 1].rows ?? []), ...(gone.rows ?? [])]));
			r.columns = kept;
		} else while (r.columns.length < count) r.columns.push(column());
		r.columnCount = count;
		touch();
	}

	function onDrop(e: DragEvent, columnId: string, index?: number) {
		e.preventDefault();
		e.stopPropagation();
		overColumn = null;
		if (dragging?.kind) addControl(dragging.kind, columnId, index);
		else if (dragging?.id) moveControlTo(dragging.id, columnId, index);
		dragging = null;
	}

	function setText(value: LocalText, v: string) {
		value[active] = v;
		touch();
	}

	function addLanguage(l: string) {
		if (!l || languages.includes(l) || languages.length >= 12) return;
		languages = [...languages, l];
		active = l;
		adding = '';
	}
	function removeLanguage(l: string) {
		if (l === main) return;
		delete name[l];
		allControls.forEach((c) => (delete c.label[l], c.hint && delete c.hint[l]));
		languages = languages.filter((x) => x !== l);
		if (active === l) active = main;
		touch();
	}
	function makeMain(l: string) {
		languages = [l, ...languages.filter((x) => x !== l)];
		touch();
	}

	const kindLabel = (k: string) => t(`frm.kind.${k}`);
	const labelOf = (c: FormControl) => pick(c.label, active, main) || '';
	const codeOk = $derived(/^[A-Z][A-Z0-9-]{1,39}$/.test(code.trim().toUpperCase()));
	const idOk = (c: FormControl) => /^[A-Za-z][A-Za-z0-9-]{0,39}$/.test(c.id) && allControls.filter((x) => x.id === c.id).length === 1;
</script>

{#snippet textField(label: string, value: LocalText, multiline = false, max = 200, required = false, formId: string | undefined = undefined)}
	<label class="flex flex-col gap-1.5 text-sm font-medium">
		<span class="flex items-center gap-2">{label}<span class="text-xs font-normal text-muted-foreground">{lname(active)}</span></span>
		{#if multiline}
			<textarea class={textareaClass} rows={2} dir={dirOf(active)} lang={active} maxlength={max} value={value[active] ?? ''} oninput={(e) => setText(value, e.currentTarget.value)} placeholder={active !== main ? (value[main] ?? '') : ''}></textarea>
		{:else}
			<input class={inputClass} form={formId} dir={dirOf(active)} lang={active} maxlength={max} required={required && active === main} value={value[active] ?? ''} oninput={(e) => setText(value, e.currentTarget.value)} placeholder={active !== main ? (value[main] ?? '') : ''} />
		{/if}
	</label>
{/snippet}

{#snippet rowsOf(list: FormRow[], depth: number)}
	{#each list as r, ri (r.id)}
		<div class="grid gap-2 rounded-xl border border-dashed bg-muted/30 p-2.5">
			<div class="flex flex-wrap items-center gap-1.5">
				<Rows3 class="size-3.5 text-muted-foreground" />
				<span class="text-xs font-medium text-muted-foreground">{t('frm.row')} {ri + 1}</span>
				<div class="ms-auto inline-flex items-center gap-0.5 rounded-lg border bg-card p-0.5" role="group" aria-label={t('frm.columns')}>
					<Columns3 class="mx-1 size-3.5 text-muted-foreground" />
					{#each [1, 2, 3, 4] as n (n)}
						<button type="button" class={cn('size-7 rounded-md text-xs font-semibold transition', r.columnCount === n ? 'bg-primary text-primary-foreground' : 'hover:bg-muted')} aria-pressed={r.columnCount === n} aria-label={t('frm.columnsN', { n })} onclick={() => setColumns(r, n)}>{n}</button>
					{/each}
				</div>
				<Button size="sm" variant="ghost" aria-label={t('svc.up')} onclick={() => shift(list, ri, -1)}><ChevronUp class="size-4" /></Button>
				<Button size="sm" variant="ghost" aria-label={t('svc.down')} onclick={() => shift(list, ri, 1)}><ChevronDown class="size-4" /></Button>
				<Button size="sm" variant="ghost" aria-label={t('frm.removeRow')} onclick={() => (list.splice(ri, 1), touch())}><Trash2 class="size-4" /></Button>
			</div>
			<div class="grid gap-2 md:[grid-template-columns:repeat(var(--cols),minmax(0,1fr))]" style={`--cols:${r.columnCount}`}>
				{#each r.columns as c (c.id)}
					<div
						role="list"
						class={cn('grid min-h-20 content-start gap-1.5 rounded-lg border-2 border-dashed bg-card p-2 transition-colors', overColumn === c.id ? 'border-primary bg-primary/5' : targetColumn === c.id ? 'border-primary/40' : 'border-border')}
						ondragover={(e) => (e.preventDefault(), (overColumn = c.id))}
						ondragleave={() => overColumn === c.id && (overColumn = null)}
						ondrop={(e) => onDrop(e, c.id)}
						onclick={() => (targetColumn = c.id)}
						onkeydown={(e) => e.key === 'Enter' && (targetColumn = c.id)}
						tabindex="-1">
						{#each c.controls as control, ci (control.id)}
							<div
								role="listitem"
								draggable="true"
								ondragstart={(e) => ((dragging = { id: control.id }), e.dataTransfer?.setData('text/plain', control.id))}
								ondragend={() => ((dragging = null), (overColumn = null))}
								ondragover={(e) => e.preventDefault()}
								ondrop={(e) => onDrop(e, c.id, ci)}
								class={cn('group flex items-center gap-2 rounded-lg border bg-background px-2 py-1.5 text-sm transition hover:border-primary/50', selectedId === control.id && 'border-primary ring-[3px] ring-primary/20', !idOk(control) && 'border-destructive')}>
								<GripVertical class="size-4 shrink-0 cursor-grab text-muted-foreground" />
								<button type="button" class="flex min-w-0 flex-1 flex-col items-start text-start" onclick={(e) => (e.stopPropagation(), (selectedId = control.id), (targetColumn = c.id))}>
									<span class="flex w-full min-w-0 items-center gap-1.5">
										{#if control.kind === 'heading'}<Heading class="size-3.5 shrink-0" />{/if}
										<span class={cn('truncate', control.kind === 'heading' ? 'font-semibold' : 'font-medium')} dir={dirOf(active)}>{labelOf(control) || t('frm.noLabel')}</span>
										{#if control.required}<span class="text-destructive">*</span>{/if}
									</span>
									<span class="text-[11px] text-muted-foreground">{kindLabel(control.kind)} · <code>{control.id}</code></span>
								</button>
								<div class="flex opacity-60 group-hover:opacity-100">
									<button type="button" class="rounded p-1 hover:bg-muted" aria-label={t('svc.up')} onclick={() => shift(c.controls, ci, -1)}><ChevronUp class="size-3.5" /></button>
									<button type="button" class="rounded p-1 hover:bg-muted" aria-label={t('svc.down')} onclick={() => shift(c.controls, ci, 1)}><ChevronDown class="size-3.5" /></button>
									<button type="button" class="rounded p-1 hover:bg-muted" aria-label={t('svc.remove')} onclick={() => removeControl(control.id)}><Trash2 class="size-3.5" /></button>
								</div>
							</div>
						{:else}
							<p class="px-1 py-3 text-center text-xs text-muted-foreground">{t('frm.dropHere')}</p>
						{/each}
						{#if c.rows?.length}{@render rowsOf(c.rows, depth + 1)}{/if}
						{#if depth < MAX_DEPTH}
							<button type="button" class="mt-1 inline-flex items-center gap-1 justify-self-start rounded-md px-1.5 py-1 text-[11px] text-muted-foreground hover:bg-muted hover:text-foreground" onclick={() => ((c.rows = [...(c.rows ?? []), row(1)]), touch())}><Plus class="size-3" />{t('frm.nestedRow')}</button>
						{/if}
					</div>
				{/each}
			</div>
		</div>
	{/each}
{/snippet}

<div class="grid gap-4">
	<EditorHeader backHref="/forms" backLabel={t('nav.forms')} icon={FormInput} name={pick(name, active, main) || (isNew ? t('frm.new') : code)}>
		{#snippet detail()}<code>{isNew ? t('frm.unsavedCode') : code}</code> · {t('frm.fieldsCount', { count: allControls.filter((c) => c.kind !== 'heading').length })}{/snippet}
		{#snippet badges()}
			{#if dirty}<Badge variant="info">{t('svc.unsaved')}</Badge>{/if}
			{#each data.form?.usedBy ?? [] as u (u)}<Badge variant="secondary">{u}</Badge>{/each}
		{/snippet}
		{#snippet actions()}
			<form id="frm-save" method="POST" action="?/save" use:enhance={() => async ({ result, update }) => {
				if (result.type === 'redirect') dirty = false;
				await update({ reset: false });
			}}>
				<input type="hidden" name="form" value={payload} />
				<Button size="sm" type="submit"><Save class="size-4" />{t('frm.save')}</Button>
			</form>
		{/snippet}
	</EditorHeader>
	{#if data.form?.usedBy?.length}<Alert>{t('frm.usedHelp')}</Alert>{/if}

	<Card class="grid gap-4 p-4 sm:grid-cols-2 sm:p-4">
		{#if isNew}
			<label class="flex flex-col gap-1.5 text-sm font-medium">
				{t('frm.code')}
				<input class={cn(inputClass, 'font-mono uppercase')} form="frm-save" name="code" required maxlength="40" pattern={'[A-Za-z][A-Za-z0-9\\-]{1,39}'} title={t('frm.codeRule')} bind:value={code} placeholder="EMPLOYMENT" aria-invalid={code && !codeOk ? 'true' : undefined} />
				<span class="text-xs font-normal text-muted-foreground">{t('frm.codeRule')}</span>
			</label>
		{/if}
		{@render textField(t('case.name'), name, false, 120, true, 'frm-save')}
		<label class={cn('flex flex-col gap-1.5 text-sm font-medium', isNew ? 'sm:col-span-2' : '')}>
			{t('frm.descriptionField')}
			<input class={inputClass} maxlength="500" bind:value={description} oninput={touch} />
		</label>
	</Card>

	<div class="flex flex-wrap items-center gap-2">
		<Tabs bind:value={tab} items={[{ value: 'design', label: t('frm.tab.design'), icon: PencilRuler }, { value: 'preview', label: t('frm.tab.preview'), icon: Eye }]} />
		<div class="flex flex-wrap items-center gap-1.5 rounded-xl border bg-card p-1.5 sm:ms-auto">
			<Languages class="ms-1 size-4 text-muted-foreground" />
			{#each languages as l (l)}
				<span class={cn('inline-flex items-center rounded-lg border text-sm transition', l === (tab === 'preview' ? previewLanguage : active) ? 'border-primary bg-primary/10 text-primary' : 'hover:bg-muted')}>
					<button type="button" class="flex min-h-8 items-center gap-1 px-2.5" onclick={() => (tab === 'preview' ? (previewLanguage = l) : (active = l))}>
						{#if l === main}<Star class="size-3 fill-current" aria-label={t('svc.lang.default')} />{/if}{lname(l)}
					</button>
					{#if l !== main && tab === 'design'}
						<button type="button" class="p-1.5 opacity-60 hover:opacity-100" title={t('svc.lang.makeDefault')} aria-label={t('svc.lang.makeDefault')} onclick={() => makeMain(l)}><Star class="size-3" /></button>
						<button type="button" class="p-1.5 opacity-60 hover:opacity-100" title={t('svc.lang.remove')} aria-label={t('svc.lang.remove')} onclick={() => removeLanguage(l)}><X class="size-3" /></button>
					{/if}
				</span>
			{/each}
			{#if tab === 'design' && languages.length < 12}
				<select class={cn(selectClass, 'w-auto')} bind:value={adding} onchange={() => addLanguage(adding)} aria-label={t('svc.lang.add')}>
					<option value="">{t('svc.lang.add')}</option>
					{#each COMMON_LANGUAGES.filter((l) => !languages.includes(l)) as l (l)}<option value={l}>{lname(l)} ({l})</option>{/each}
				</select>
			{/if}
		</div>
	</div>

	{#if tab === 'design'}
		<div class="grid items-start gap-4 lg:grid-cols-[13rem_minmax(0,1fr)_20rem]">
			<!-- Palette: drag a control onto a column, or click it to add it to the chosen column. -->
			<Card class="grid gap-2 p-3 lg:sticky lg:top-20">
				<p class="text-xs font-semibold tracking-wide text-muted-foreground uppercase">{t('frm.palette')}</p>
				{#each KINDS as k (k.kind)}
					{@const Icon = k.icon}
					<button
						type="button"
						draggable="true"
						ondragstart={(e) => ((dragging = { kind: k.kind }), e.dataTransfer?.setData('text/plain', k.kind))}
						ondragend={() => ((dragging = null), (overColumn = null))}
						onclick={() => addControl(k.kind)}
						class="flex cursor-grab items-center gap-2.5 rounded-lg border bg-background px-3 py-2 text-sm font-medium transition hover:-translate-y-px hover:border-primary/50 hover:shadow-sm active:cursor-grabbing">
						<span class="flex size-7 items-center justify-center rounded-md bg-primary/10 text-primary"><Icon class="size-4" /></span>{kindLabel(k.kind)}
					</button>
				{/each}
				<p class="text-xs text-muted-foreground">{t('frm.paletteHelp')}</p>
			</Card>

			<!-- Canvas -->
			<div class="grid gap-3">
				{@render rowsOf(layout.rows, 1)}
				<Button variant="outline" class="justify-self-start" onclick={() => ((layout.rows = [...layout.rows, row(1)]), touch())}><Plus class="size-4" />{t('frm.addRow')}</Button>
			</div>

			<!-- Properties -->
			<Card class="grid gap-4 p-4 lg:sticky lg:top-20">
				<p class="text-xs font-semibold tracking-wide text-muted-foreground uppercase">{t('frm.properties')}</p>
				{#if selected}
					<div class="flex items-center gap-2"><Badge variant="secondary">{kindLabel(selected.kind)}</Badge></div>
					<label class="flex flex-col gap-1.5 text-sm font-medium">
						{t('frm.controlId')}
						<input class={cn(inputClass, 'font-mono')} maxlength="40" value={selected.id} aria-invalid={idOk(selected) ? undefined : 'true'} oninput={(e) => { const v = e.currentTarget.value.trim(); selected.id = v; selectedId = v; touch(); }} />
						<span class="text-xs font-normal text-muted-foreground">{t('frm.controlIdHelp')}</span>
					</label>
					{@render textField(selected.kind === 'heading' ? t('frm.headingText') : t('frm.label'), selected.label, false, 200, true)}
					{#if selected.kind !== 'heading'}
						{@render textField(t('frm.hint'), (selected.hint ??= {}), true, 500)}
						<label class="flex items-center gap-2.5 text-sm font-medium">
							<input type="checkbox" checked={!!selected.required} onchange={(e) => ((selected.required = e.currentTarget.checked), touch())} />
							{selected.kind === 'toggle' ? t('frm.mustConfirm') : t('frm.required')}
						</label>
					{/if}
					{#if selected.kind === 'comboList'}
						<label class="flex flex-col gap-1.5 text-sm font-medium">
							{t('frm.lookup')}
							<select class={selectClass} required value={selected.lookup ?? ''} onchange={(e) => ((selected.lookup = e.currentTarget.value), touch())}>
								<option value="">{t('frm.chooseLookup')}</option>
								{#each lookupNames as l (l)}<option value={l}>{l} ({data.lookups[l].length})</option>{/each}
								{#if selected.lookup && !lookupNames.includes(selected.lookup)}<option value={selected.lookup}>{selected.lookup}</option>{/if}
							</select>
							<span class="text-xs font-normal text-muted-foreground">{t('frm.lookupHelp')} <a class="font-medium text-primary hover:underline" href="/lookups">{t('nav.lookups')}</a></span>
							{#if !lookupNames.length}<span class="text-xs font-normal text-destructive">{t('frm.noLookups')}</span>{/if}
						</label>
					{/if}
					<Button variant="outline" size="sm" class="justify-self-start text-destructive" onclick={() => removeControl(selected.id)}><Trash2 class="size-4" />{t('frm.removeControl')}</Button>
				{:else}
					<p class="text-sm text-muted-foreground">{t('frm.selectHelp')}</p>
				{/if}
			</Card>
		</div>
	{:else}
		<Card class="grid max-w-3xl gap-4 p-4 sm:p-5" dir={dirOf(previewLanguage)}>
			<div>
				<h2 class="text-lg font-semibold" lang={previewLanguage}>{pick(name, previewLanguage, main) || t('frm.new')}</h2>
				<p class="text-sm text-muted-foreground">{t('frm.previewHelp')}</p>
			</div>
			<form class="grid gap-4" onsubmit={(e) => (e.preventDefault(), toast.success(t('frm.previewOk')))}>
				<ApplicantFormView layout={$state.snapshot(layout)} language={previewLanguage} defaultLanguage={main} lookups={data.lookups} namePrefix="preview:" chooseLabel={t('frm.choose')} />
				<Button type="submit" variant="outline" class="justify-self-start">{t('frm.previewCheck')}</Button>
			</form>
		</Card>
	{/if}
</div>
