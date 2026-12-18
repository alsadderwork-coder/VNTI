<script lang="ts" module>
	import type { LocalText } from './content-languages.js';

	/** ADR-059: a form a country designs (as AMAN's form designer), rendered for the traveller and in the builder's preview. */
	export type FormControlKind = 'heading' | 'textbox' | 'textarea' | 'toggle' | 'datepicker' | 'comboList';
	export interface FormControl {
		id: string;
		kind: FormControlKind;
		label: LocalText;
		hint?: LocalText | null;
		required?: boolean;
		lookup?: string | null;
	}
	export interface FormColumn {
		id: string;
		controls: FormControl[];
		rows?: FormRow[] | null;
	}
	export interface FormRow {
		id: string;
		columnCount: number;
		columns: FormColumn[];
	}
	export interface FormLayout {
		version?: number;
		rows: FormRow[];
	}
	export interface ApplicantForm {
		code: string;
		nationalities?: string[] | null;
		name?: LocalText | null;
		layout?: FormLayout | null;
	}
	export type LookupOptions = Record<string, { code: string; label: LocalText }[]>;

	/** The form for an applicant's nationality: the one that lists it, else the one for every other nationality. */
	export function formFor(forms: ApplicantForm[] | null | undefined, nationality: string | null | undefined): ApplicantForm | null {
		if (!forms?.length) return null;
		return (nationality ? forms.find((f) => f.nationalities?.includes(nationality)) : undefined) ?? forms.find((f) => !f.nationalities?.length) ?? null;
	}

	/** Every control in reading order, as the server walks them. */
	export function controlsOf(layout: FormLayout | null | undefined): FormControl[] {
		const out: FormControl[] = [];
		const walk = (rows?: FormRow[] | null) =>
			(rows ?? []).forEach((r) => r.columns.forEach((c) => (out.push(...c.controls), walk(c.rows))));
		walk(layout?.rows);
		return out;
	}
</script>

<script lang="ts">
	import { inputClass } from './input.svelte';
	import { selectClass } from './select.svelte';
	import { textareaClass } from './textarea.svelte';
	import { dirOf, pick, pickedLanguage } from './content-languages.js';
	import { cn } from './utils.js';

	let {
		layout,
		language,
		defaultLanguage = 'en',
		lookups = {},
		namePrefix = '',
		values = {},
		disabled = false,
		chooseLabel = 'Choose…',
		class: className
	}: {
		layout: FormLayout;
		language: string;
		defaultLanguage?: string;
		lookups?: LookupOptions | null;
		namePrefix?: string;
		values?: Record<string, string>;
		disabled?: boolean;
		chooseLabel?: string;
		class?: string;
	} = $props();

	const text = (v: LocalText | null | undefined) => pick(v, language, defaultLanguage) ?? '';
	const lang = (v: LocalText | null | undefined) => pickedLanguage(v, language, defaultLanguage);
</script>

{#snippet control(c: FormControl)}
	{@const name = `${namePrefix}${c.id}`}
	{@const hintId = `${name}-hint`}
	{#if c.kind === 'heading'}
		<h3 class="text-base font-semibold tracking-tight" lang={lang(c.label)} dir={dirOf(lang(c.label))}>{text(c.label)}</h3>
	{:else if c.kind === 'toggle'}
		<div data-field class="grid gap-1">
			<label class="flex items-start gap-2.5 text-sm font-medium leading-snug">
				<input type="checkbox" class="mt-0.5" {name} value="yes" required={c.required} checked={values[c.id] === 'yes'} {disabled} aria-describedby={c.hint ? hintId : undefined} />
				<span lang={lang(c.label)}>{text(c.label)}</span>
			</label>
			<input type="hidden" {name} value="no" />
			{#if c.hint}<p id={hintId} class="ps-7 text-xs text-muted-foreground" lang={lang(c.hint)}>{text(c.hint)}</p>{/if}
		</div>
	{:else}
		<div data-field class="grid gap-1">
			<label class="flex min-w-0 flex-col gap-1.5 text-sm leading-snug font-medium">
				<span lang={lang(c.label)}>{text(c.label)}</span>
				{#if c.kind === 'textarea'}
					<textarea class={textareaClass} {name} rows={3} maxlength={2000} required={c.required} {disabled} aria-describedby={c.hint ? hintId : undefined}>{values[c.id] ?? ''}</textarea>
				{:else if c.kind === 'datepicker'}
					<input class={inputClass} type="date" {name} required={c.required} value={values[c.id] ?? ''} {disabled} aria-describedby={c.hint ? hintId : undefined} />
				{:else if c.kind === 'comboList'}
					<select class={selectClass} {name} required={c.required} value={values[c.id] ?? ''} {disabled} aria-describedby={c.hint ? hintId : undefined}>
						<option value="">{chooseLabel}</option>
						{#each lookups?.[c.lookup ?? ''] ?? [] as o (o.code)}<option value={o.code}>{text(o.label) || o.code}</option>{/each}
					</select>
				{:else}
					<input class={inputClass} {name} maxlength={200} required={c.required} value={values[c.id] ?? ''} {disabled} aria-describedby={c.hint ? hintId : undefined} />
				{/if}
			</label>
			{#if c.hint}<p id={hintId} class="text-xs text-muted-foreground" lang={lang(c.hint)}>{text(c.hint)}</p>{/if}
		</div>
	{/if}
{/snippet}

{#snippet rows(list: FormRow[])}
	{#each list as row (row.id)}
		<div class="grid gap-4 md:[grid-template-columns:repeat(var(--cols),minmax(0,1fr))]" style={`--cols:${row.columnCount}`}>
			{#each row.columns as column (column.id)}
				<div class="grid content-start gap-4">
					{#each column.controls as c (c.id)}{@render control(c)}{/each}
					{#if column.rows?.length}{@render rows(column.rows)}{/if}
				</div>
			{/each}
		</div>
	{/each}
{/snippet}

<div class={cn('grid gap-4', className)}>
	{@render rows(layout.rows)}
</div>
