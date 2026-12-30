<!-- A list the country keeps: one row each, the text in English and Arabic and what the entry is for. A new entry gets its code from the English text; a code never changes afterwards. -->
<script lang="ts" module>
	export type LabelRow = { code: string; label: Record<string, string>; uses: string[] };
	const slug = (text: string) => text.toLowerCase().normalize('NFKD').replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '').slice(0, 40).replace(/-+$/, '');
	/** The rows as they are sent, each with a code of its own. */
	export function withCodes(rows: LabelRow[]): LabelRow[] {
		const taken = new Set(rows.map((r) => r.code).filter(Boolean));
		return rows.map((r) => {
			if (r.code) return r;
			const base = slug(r.label.en ?? '') || 'entry';
			let code = base;
			for (let i = 2; taken.has(code); i++) code = `${base.slice(0, 36)}-${i}`;
			taken.add(code);
			return { ...r, code };
		});
	}
</script>

<script lang="ts">
	import { Plus, Trash2 } from '@lucide/svelte';
	import { inputClass } from '@vnti/ui/input.svelte';
	import Button from '@vnti/ui/button.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';

	let { rows = $bindable(), uses = [], single = false, addLabel, disabled, onchange }: { rows: LabelRow[]; /** What an entry can be for; none: no such column. */ uses?: { value: string; label: string }[]; /** One use for each entry. */ single?: boolean; addLabel: string; disabled: boolean; onchange?: () => void } = $props();
	const { t } = $derived(i18n(page.data.locale));
	const toggle = (row: LabelRow, value: string, on: boolean) => ((row.uses = on ? [...row.uses, value] : row.uses.filter((u) => u !== value)), onchange?.());
</script>

<div class="relative overflow-x-auto">
	<table class="w-full min-w-[36rem] text-sm">
		<thead><tr class="text-xs text-muted-foreground"><th class="pb-2 pe-2 text-start font-medium">{t('set.rows.en')}</th><th class="pb-2 pe-2 text-start font-medium">{t('set.rows.ar')}</th>{#if uses.length}<th class="pb-2 pe-2 text-start font-medium">{t('set.rows.for')}</th>{/if}{#if !disabled}<th class="w-10"><span class="sr-only">{t('ui.actions')}</span></th>{/if}</tr></thead>
		<tbody>
			{#each rows as row, i (row)}
				<tr class="border-t align-top" title={row.code || undefined}>
					<td class="py-2 pe-2">{#if disabled}{row.label.en}{:else}<input class={inputClass} aria-label={t('set.rows.en')} bind:value={row.label.en} maxlength={200} required />{/if}</td>
					<td class="px-2 py-2" dir="rtl">{#if disabled}{row.label.ar}{:else}<input class={inputClass} aria-label={t('set.rows.ar')} bind:value={row.label.ar} maxlength={200} />{/if}</td>
					{#if uses.length}
						<td class="py-2 pe-2">
							{#if disabled}{row.uses.map((u) => uses.find((x) => x.value === u)?.label ?? u).join(t('common.listSeparator'))}
							{:else if single}<select class={inputClass} aria-label={t('set.rows.for')} value={row.uses[0]} onchange={(e) => ((row.uses = [e.currentTarget.value]), onchange?.())}>{#each uses as u (u.value)}<option value={u.value}>{u.label}</option>{/each}</select>
							{:else}<div class="flex min-h-9 flex-wrap items-center gap-3">{#each uses as u (u.value)}<label class="flex items-center gap-1.5"><input type="checkbox" checked={row.uses.includes(u.value)} onchange={(e) => toggle(row, u.value, e.currentTarget.checked)} />{u.label}</label>{/each}</div>{/if}
						</td>
					{/if}
					{#if !disabled}<td class="py-2"><Button type="button" variant="ghost" size="icon" aria-label={t('set.reason.remove')} title={t('set.reason.remove')} onclick={() => (rows.splice(i, 1), onchange?.())}><Trash2 class="size-4" /></Button></td>{/if}
				</tr>
			{/each}
		</tbody>
	</table>
</div>
{#if !disabled}<div><Button type="button" variant="outline" size="sm" onclick={() => (rows.push({ code: '', label: { en: '', ar: '' }, uses: single && uses[0] ? [uses[0].value] : [] }), onchange?.())}><Plus class="size-4" />{addLabel}</Button></div>{/if}
