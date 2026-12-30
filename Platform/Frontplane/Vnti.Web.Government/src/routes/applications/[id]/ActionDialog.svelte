<!--
	Ahmad 23 December 2026: the officer's action on a case is a popup. First what to do, as tiles; then only the fields
	that action needs, and one button that sends it. A refusal of the server stays in the popup; when it succeeds the
	officer is back on the table. Used by the home country and by every destination, which share this page.
-->
<script lang="ts" module>
	export type CaseAction = 'grant' | 'refuse' | 'rfi' | 'employerReview' | 'runAgain';
</script>

<script lang="ts">
	import { enhance } from '@vnti/ui/enhance';
	import { page } from '$app/state';
	import { Briefcase, CircleCheck, CircleX, FileQuestion, RotateCw } from '@lucide/svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Dialog from '@vnti/ui/dialog.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import { pick } from '@vnti/ui/content-languages';
	import { i18n } from '#lib/i18n.js';
	import type { CountryFormSummary } from '#lib/forms/types.js';
	import type { CaseDetail, RequestableDocument } from '#lib/types.js';

	let {
		open = $bindable(false),
		available,
		detail,
		forms,
		documents
	}: {
		open?: boolean;
		available: CaseAction[];
		detail: CaseDetail;
		forms: CountryFormSummary[];
		/** What may be asked for: the country's lookup and the additional documents. */
		documents: RequestableDocument[];
	} = $props();

	const { t } = $derived(i18n(page.data.locale));
	const look = {
		grant: { icon: CircleCheck, tone: 'text-success bg-success/10', on: 'border-success bg-success/5 ring-success/30' },
		refuse: { icon: CircleX, tone: 'text-destructive bg-destructive/10', on: 'border-destructive bg-destructive/5 ring-destructive/30' },
		rfi: { icon: FileQuestion, tone: 'text-primary bg-primary/10', on: 'border-primary bg-primary/5 ring-primary/30' },
		employerReview: { icon: Briefcase, tone: 'text-primary bg-primary/10', on: 'border-primary bg-primary/5 ring-primary/30' },
		runAgain: { icon: RotateCw, tone: 'text-primary bg-primary/10', on: 'border-primary bg-primary/5 ring-primary/30' }
	} as const;
	const maxDocuments = 10;

	let picked = $state<CaseAction | null>(null);
	// One possible action needs no choice.
	const action = $derived(picked && available.includes(picked) ? picked : available.length === 1 ? available[0] : null);
	const post = $derived(action === 'grant' || action === 'refuse' ? 'decide' : action);
	const danger = $derived(action === 'refuse');
	const reasons = $derived((detail.decisionReasons ?? []).filter((r) => r.outcome === action));
	// ADR-092: Grant opens with the country's usual reason, unless something in the case speaks against it. Refuse never does.
	const preselected = $derived(action === 'grant' ? (reasons.find((r) => r.code === detail.preselectedGrantReason)?.code ?? null) : null);
	let asked = $state<string[]>([]);
	let optional = $state<string[]>([]);
	const additional = $derived(asked.some((c) => c.startsWith('additional-')));
	let refused = $state('');
	let busy = $state(false);

	$effect(() => {
		if (open) return;
		picked = null;
		asked = [];
		optional = [];
		refused = '';
	});
</script>

<Dialog bind:open title={t('case.action.title')} description={`${detail.summary.applicationNumber}${detail.package ? ` · ${detail.package.applicant.givenNames} ${detail.package.applicant.surname}` : ''}`} closeLabel={t('ui.close')} class="max-w-2xl">
	<form
		method="POST"
		action={`?/${post}`}
		class="grid gap-4"
		use:enhance={() => {
			busy = true;
			refused = '';
			return async ({ result, update }) => {
				busy = false;
				if (result.type === 'failure') refused = String(result.data?.error ?? '');
				else open = false;
				await update({ reset: false });
			};
		}}>
		<fieldset>
			<legend class="mb-2 text-sm font-medium">{t('case.action.choose')}</legend>
			<div class="grid gap-2 sm:grid-cols-2">
				{#each available as a (a)}
					{@const Icon = look[a].icon}
					<label class={['flex cursor-pointer items-center gap-3 sm:odd:last:col-span-2 rounded-xl border p-3 transition-[border-color,background-color,box-shadow] duration-150 has-[:focus-visible]:ring-[3px] has-[:focus-visible]:ring-ring/50', action === a ? `ring-2 ${look[a].on}` : 'hover:border-primary/40 hover:bg-muted/50']}>
						<input type="radio" name="caseAction" value={a} class="sr-only" checked={action === a} onchange={() => (picked = a)} />
						<span class={['flex size-9 shrink-0 items-center justify-center rounded-lg', look[a].tone]}><Icon class="size-5" /></span>
						<span class="grid leading-snug"><span class="text-sm font-semibold">{t(`case.action.${a}`)}</span><span class="text-xs text-muted-foreground">{t(`case.action.${a}.help`)}</span></span>
					</label>
				{/each}
			</div>
		</fieldset>

		{#if refused}<Alert variant="destructive" formError>{refused}</Alert>{/if}

		{#key action}
			{#if action}
				<div class="grid gap-3 border-t pt-4">
					{#if post === 'decide'}
						<input type="hidden" name="outcome" value={action === 'grant' ? 'Grant' : 'Refuse'} />
						<Label>{t('case.decision.reason')}<Select name="reasonCode" required>
							<option value="" disabled selected={!preselected}>{t('case.decision.reasonPick')}</option>
							{#each reasons as r (r.code)}<option value={r.code} selected={r.code === preselected}>{pick(r.label, page.data.locale)}</option>{/each}
						</Select><span class="text-xs font-normal text-muted-foreground">{t(action === 'grant' ? 'case.decision.reasonGrant' : (detail.refusalReasonShown ?? true) ? 'case.decision.reasonShown' : 'case.decision.reasonHidden')}</span></Label>
						<Label>{t('case.decision.internalNote')}<Textarea name="reasonText" rows={2} required={action === 'refuse'} /><span class="text-xs font-normal text-muted-foreground">{t('case.decision.internalNoteHelp')}</span></Label>
						{#if detail.travellerNoteAllowed}
							<Label>{t('case.decision.travellerNote')}<Textarea name="travellerNote" rows={2} maxlength={1000} /><span class="text-xs font-normal text-muted-foreground">{t('case.decision.travellerNoteHelp')}</span></Label>
						{/if}
						{#if detail.tellsOtherCountries}
							<!-- ADR-095: the level itself goes by the country's setting; this note is the only free text other countries get. -->
							<Label>{t('case.decision.countriesNote')}<Textarea name="noteForCountries" rows={2} maxlength={1000} /><span class="text-xs font-normal text-muted-foreground">{t('case.decision.countriesNoteHelp')}</span></Label>
						{/if}
					{:else if action === 'rfi'}
						<fieldset>
							<legend class="mb-1.5 text-sm font-medium">{t('case.rfi.documentsAsk')} <span class="font-normal text-muted-foreground">{asked.length ? t('case.rfi.chosen', { count: asked.length }) : ''}</span></legend>
							<ul class="max-h-60 divide-y overflow-y-auto rounded-lg border">
								{#each documents as doc (doc.code)}
									{@const on = asked.includes(doc.code)}
									<li class={['flex min-h-10 items-center gap-3 px-3 text-sm', on && 'bg-primary/5']}>
										<label class="flex flex-1 cursor-pointer items-center gap-2.5 py-1.5">
											<input type="checkbox" name="document" value={doc.code} bind:group={asked} disabled={!on && asked.length >= maxDocuments} />{pick(doc.label, page.data.locale) || doc.code}
										</label>
										{#if on}
											<label class="flex cursor-pointer items-center gap-1.5 text-xs text-muted-foreground"><input type="checkbox" name="documentOptional" value={doc.code} bind:group={optional} />{t('case.rfi.optional')}</label>
										{/if}
									</li>
								{/each}
							</ul>
						</fieldset>
						<Label>{t('case.rfi.note')}<Textarea name="question" rows={3} required maxlength={2000} /><span class="text-xs font-normal text-muted-foreground">{t(additional ? 'case.rfi.noteAdditional' : 'case.rfi.noteHelp')}</span></Label>
						<div class="grid gap-3 sm:grid-cols-2">
							<Label>{t('case.rfi.days')}<Input name="days" type="number" min="1" max="30" placeholder={t('case.rfi.daysDefault')} /></Label>
							{#if forms.length}
								<Label>{t('case.rfi.formAsk')}
									<Select name="formCode">
										<option value="">{t('case.rfi.noForm')}</option>
										{#each forms as fm (fm.code)}<option value={fm.code}>{pick(fm.name, page.data.locale) || fm.code}</option>{/each}
									</Select>
								</Label>
							{/if}
						</div>
					{:else if action === 'employerReview'}
						<Label>{t('case.employer.note')}<Textarea name="reason" rows={2} required maxlength={1000} /></Label>
					{:else}
						<p class="text-sm text-muted-foreground">{t('case.action.runAgain.text')}</p>
						<Label>{t('common.reasonAudited')}<Textarea name="reason" required minlength={3} maxlength={1000} rows={2} /></Label>
					{/if}
				</div>
			{/if}
		{/key}

		<div class="flex flex-col-reverse gap-2 border-t pt-4 sm:flex-row sm:justify-end">
			<Button variant="outline" onclick={() => (open = false)}>{t('ui.cancel')}</Button>
			<Button type="submit" variant={danger ? 'destructive' : 'default'} disabled={!action || busy}>{action ? t(`case.action.${action}.send`) : t('case.action.pickFirst')}</Button>
		</div>
	</form>
</Dialog>
