<script lang="ts">
	import Self from './ConditionBuilder.svelte';
	import { Plus, X, Layers } from '@lucide/svelte';
	import type { ConditionGroup, ConditionRule } from '#lib/workflow.js';
	import type { FactDescriptor } from './types.js';

	/**
	 * Builds a condition tree (ADR-038 C5) like AMAN's condition editor: AND/OR groups of field, operator, value
	 * rows, nested up to four levels. Only facts from the catalogue and operators valid for each fact's type.
	 */
	let {
		group = $bindable(),
		facts,
		operators,
		locale,
		t,
		readonly = false,
		depth = 1,
		onremove
	}: {
		group: ConditionGroup;
		facts: FactDescriptor[];
		operators: Record<string, string[]>;
		locale: 'en' | 'ar';
		t: (key: string, params?: Record<string, string | number>) => string;
		readonly?: boolean;
		depth?: number;
		onremove?: () => void;
	} = $props();

	const fact = (field: string) => facts.find((f) => f.field === field);
	const opsFor = (field: string) => operators[fact(field)?.type ?? 'text'] ?? [];
	const needsValue = (op: string) => op !== 'isNull' && op !== 'isNotNull';
	const needsList = (op: string) => op === 'in' || op === 'notIn';

	function update(next: Partial<ConditionGroup>) {
		group = { ...group, ...next };
	}
	function setRule(index: number, rule: ConditionRule) {
		update({ rules: (group.rules ?? []).map((r, i) => (i === index ? rule : r)) });
	}
	function addRule() {
		const first = facts[0];
		update({ rules: [...(group.rules ?? []), { field: first?.field ?? '', operator: opsFor(first?.field ?? '')[0] ?? 'equals', value: '' }] });
	}
	function changeField(index: number, field: string) {
		const op = opsFor(field)[0] ?? 'equals';
		setRule(index, { field, operator: op, value: fact(field)?.type === 'boolean' ? 'true' : '' });
	}
</script>

<div class="grid gap-2 rounded-lg border border-dashed p-2.5 {depth > 1 ? 'bg-muted/30' : ''}">
	<div class="flex items-center gap-2 text-xs">
		<div class="inline-flex rounded-md border p-0.5" role="radiogroup" aria-label={t('cond.combine')}>
			{#each ['and', 'or'] as c (c)}
				<button
					type="button"
					role="radio"
					aria-checked={group.combine === c}
					disabled={readonly}
					class="rounded px-2 py-0.5 font-medium transition {group.combine === c ? 'bg-primary text-primary-foreground' : 'text-muted-foreground hover:bg-muted'}"
					onclick={() => update({ combine: c as 'and' | 'or' })}>{t(`cond.${c}`)}</button>
			{/each}
		</div>
		<span class="text-muted-foreground">{t(group.combine === 'and' ? 'cond.allOf' : 'cond.anyOf')}</span>
		{#if onremove && !readonly}
			<button type="button" class="ms-auto text-muted-foreground hover:text-destructive" aria-label={t('cond.removeGroup')} onclick={onremove}><X class="size-3.5" /></button>
		{/if}
	</div>

	{#each group.rules ?? [] as rule, i (i)}
		{@const f = fact(rule.field)}
		<div class="grid grid-cols-[1fr_auto] items-start gap-1.5 animate-pop">
			<div class="grid gap-1.5 sm:grid-cols-[minmax(0,1.4fr)_minmax(0,1fr)_minmax(0,1fr)]">
				<select class="h-8 rounded-md border bg-background px-2 text-xs" aria-label={t('cond.field')} disabled={readonly} value={rule.field} onchange={(e) => changeField(i, e.currentTarget.value)}>
					{#if !f}<option value={rule.field}>{rule.field}</option>{/if}
					{#each facts as option (option.field)}
						<option value={option.field}>{option.name[locale]}</option>
					{/each}
				</select>
				<select class="h-8 rounded-md border bg-background px-2 text-xs" aria-label={t('cond.operator')} disabled={readonly} value={rule.operator} onchange={(e) => setRule(i, { ...rule, operator: e.currentTarget.value })}>
					{#each opsFor(rule.field) as op (op)}<option value={op}>{t(`cond.op.${op}`)}</option>{/each}
				</select>
				{#if needsValue(rule.operator)}
					{#if needsList(rule.operator)}
						<input
							class="h-8 rounded-md border bg-background px-2 text-xs"
							aria-label={t('cond.values')}
							placeholder={f?.values?.join(', ') ?? t('cond.commaSeparated')}
							disabled={readonly}
							value={(rule.values ?? []).join(', ')}
							onchange={(e) => setRule(i, { ...rule, value: null, values: e.currentTarget.value.split(',').map((v) => v.trim()).filter(Boolean) })} />
					{:else if f?.type === 'boolean'}
						<select class="h-8 rounded-md border bg-background px-2 text-xs" aria-label={t('cond.value')} disabled={readonly} value={rule.value ?? 'true'} onchange={(e) => setRule(i, { ...rule, value: e.currentTarget.value })}>
							<option value="true">{t('cond.yes')}</option><option value="false">{t('cond.no')}</option>
						</select>
					{:else if f?.values?.length}
						<select class="h-8 rounded-md border bg-background px-2 text-xs" aria-label={t('cond.value')} disabled={readonly} value={rule.value ?? ''} onchange={(e) => setRule(i, { ...rule, value: e.currentTarget.value })}>
							{#each f.values as v (v)}<option value={v}>{v}</option>{/each}
						</select>
					{:else}
						<input class="h-8 rounded-md border bg-background px-2 text-xs" aria-label={t('cond.value')} inputmode={f?.type === 'number' ? 'decimal' : 'text'} disabled={readonly} value={rule.value ?? ''} onchange={(e) => setRule(i, { ...rule, value: e.currentTarget.value })} />
					{/if}
				{/if}
			</div>
			{#if !readonly}
				<button type="button" class="mt-1.5 text-muted-foreground hover:text-destructive" aria-label={t('cond.removeRule')} onclick={() => update({ rules: (group.rules ?? []).filter((_, x) => x !== i) })}><X class="size-3.5" /></button>
			{/if}
		</div>
	{/each}

	{#each group.groups ?? [] as _, gi (gi)}
		<Self
			bind:group={group.groups![gi]}
			{facts}
			{operators}
			{locale}
			{t}
			{readonly}
			depth={depth + 1}
			onremove={() => update({ groups: (group.groups ?? []).filter((_, x) => x !== gi) })} />
	{/each}

	{#if !readonly}
		<div class="flex gap-3 text-xs">
			<button type="button" class="inline-flex items-center gap-1 font-medium text-primary hover:underline" onclick={addRule}><Plus class="size-3" />{t('cond.addRule')}</button>
			{#if depth < 4}
				<button type="button" class="inline-flex items-center gap-1 font-medium text-primary hover:underline" onclick={() => update({ groups: [...(group.groups ?? []), { combine: 'and', rules: [] }] })}><Layers class="size-3" />{t('cond.addGroup')}</button>
			{/if}
		</div>
	{/if}
</div>
