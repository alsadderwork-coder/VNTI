<script lang="ts">
	import { inputClass } from '@vnti/ui/input.svelte';
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Input from '@vnti/ui/input.svelte';
	import { enhance } from '@vnti/ui/enhance';
	import { page } from '$app/state';
	import { toast } from 'svelte-sonner';
	import { Settings2, Plus, Copy, Send, CheckCheck, Undo2, Palette, Timer, ScanFace, Landmark, Globe2, Gauge, Gavel, Flag, UserCheck, BookUser, Repeat, MessageSquare, ShieldOff, Workflow, Radar, Plane, Receipt, Share2, FileX2, ArrowLeftRight, Type, Clock, Trash2, Save } from '@lucide/svelte';
	import { normaliseRisk } from '#lib/settings/RiskMatrixEditor.svelte';
	import LabelRows, { withCodes, type LabelRow } from '#lib/settings/LabelRows.svelte';
	import SettingsCard from '#lib/settings/SettingsCard.svelte';
	import Switch from '#lib/settings/Switch.svelte';
	import { settingsTabs, tabOfProblem, type SettingsTab } from '#lib/settings/tabs.js';
	import { flushSync } from 'svelte';
	import { replaceState } from '$app/navigation';
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import LegalBasisPanel from '#lib/products/LegalBasisPanel.svelte';
	import { brandingStyle, coloursOf } from '@vnti/ui/branding';
	import { flagOf } from '@vnti/ui/flag-colours';
	import FlagRibbon from '@vnti/ui/flag-ribbon.svelte';
	import BrandMark from '@vnti/ui/brand-mark.svelte';
	import { cn } from '@vnti/ui/utils';
	import Select from '@vnti/ui/select.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { AfterApproval, SettingsVersion } from './+page.server.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, status, country } = $derived(i18n(page.data.locale));

	let selectedId = $state<string | null>(null);
	let fresh = $state(false);
	let returning = $state(false);
	let formElement = $state<HTMLFormElement>();
	/** ADR-093: six tabs over one form; the address keeps the tab, a dot marks a tab with changes that are not saved. */
	const asked = page.url.searchParams.get('tab') as SettingsTab;
	let tab = $state<SettingsTab>(settingsTabs.includes(asked) ? asked : 'apply');
	let changed = $state<SettingsTab[]>([]);
	function open(next: SettingsTab) {
		tab = next;
		const url = new URL(location.href);
		url.searchParams.set('tab', next);
		// eslint-disable-next-line svelte/no-navigation-without-resolve
		replaceState(url, page.state);
	}
	const touch = (which: SettingsTab = tab) => {
		if (!changed.includes(which)) changed.push(which);
	};
	/** A field in another tab that is not right: open that tab first, so its message can be read. */
	function checkTabs() {
		const at = formElement?.querySelector<HTMLElement>('input:invalid, select:invalid, textarea:invalid')?.closest<HTMLElement>('[data-tab]')?.dataset.tab as SettingsTab | undefined;
		if (at && at !== tab) flushSync(() => open(at));
	}
	const choose = (id: string | null) => {
		if (changed.length && !confirm(t('set.unsaved'))) return false;
		changed = [];
		fresh = id === null;
		selectedId = id;
		return true;
	};
	const active = $derived(data.versions.find((v) => v.status === 'Active'));
	const selected = $derived(data.versions.find((v) => v.id === selectedId) ?? (fresh ? null : active ?? data.versions[0] ?? null));
	const editable = $derived(fresh || selected?.status === 'Draft');
	// Live preview of the branding while it is edited. ADR-077: a country starts from the colours of its flag.
	const flag = $derived(flagOf(page.data.country));
	let b = $state({ title: '', titleAr: '', slogan: '', sloganAr: '', primary: '', accent: '', sidebar: '', loginBackdrop: 'aurora', logo: '' });
	$effect(() => {
		const src = fresh ? null : selected?.body.branding;
		const colours = coloursOf(src, page.data.country);
		b = { title: src?.title ?? '', titleAr: src?.titleAr ?? '', slogan: src?.slogan ?? '', sloganAr: src?.sloganAr ?? '', primary: colours.primary, accent: colours.accent, sidebar: colours.sidebar, loginBackdrop: src?.loginBackdrop ?? 'aurora', logo: src?.logo ?? '' };
	});
	$effect(() => {
		if (form?.error) {
			toast.error(form.error);
			const at = tabOfProblem(form.error);
			if (at) open(at);
		}
		else if (form?.done) {
			toast.success(form.done);
			changed = [];
			if (form.selected) {
				selectedId = form.selected;
				fresh = false;
			}
		}
	});
	const usesFlag = $derived(b.primary.toLowerCase() === flag.primary && b.accent.toLowerCase() === flag.accent && b.sidebar.toLowerCase() === flag.sidebar);
	const previewStyle = $derived(brandingStyle(b, page.data.country, page.data.theme === 'dark' ? 'dark' : 'light'));
	function readLogo(e: Event & { currentTarget: HTMLInputElement }) {
		const file = e.currentTarget.files?.[0];
		if (!file) return;
		if (file.size > 150 * 1024) {
			toast.error(t('set.logoTooBig'));
			return;
		}
		const reader = new FileReader();
		reader.onload = () => (b.logo = String(reader.result));
		reader.readAsDataURL(file);
	}
	const src = $derived((fresh ? active : selected)?.body);
	const handling = $derived(src?.caseHandling);
	const app = $derived(src?.applications);
	const trips = $derived(src?.trips);
	/** A setting from before ADR-092 was kept in hours; 8 was the value nobody had chosen. */
	const claimMinutes = $derived(!handling ? 30 : (handling.claimIdleMinutes ?? (handling.claimIdleHours == null ? 0 : handling.claimIdleHours === 8 ? 30 : handling.claimIdleHours * 60)) || '');
	const standard: AfterApproval = { officerSuspend: 'at-once', officerReinstate: 'not-allowed', officerRevoke: 'needs-approval', supervisorSuspend: 'at-once', supervisorReinstate: 'at-once', supervisorRevoke: 'at-once' };
	const after = $derived({ ...standard, ...(handling?.afterApproval ?? {}) });
	const copy = (rows: { code: string; label: Record<string, string> }[], uses: (r: never) => string[] = () => []) => rows.map((r) => ({ code: r.code, label: { en: r.label.en ?? '', ar: r.label.ar ?? '', ...r.label }, uses: uses(r as never) }));
	let reasons = $state<LabelRow[]>([]);
	let statusReasons = $state<LabelRow[]>([]);
	let bases = $state<LabelRow[]>([]);
	let withheld = $state<{ destination: string; documentType: string }[]>([]);
	let askFines = $state(false);
	$effect(() => {
		reasons = copy(handling?.decisionReasons ?? [], (r: { outcome: string }) => [r.outcome]);
		statusReasons = copy(handling?.statusReasons ?? [], (r: { actions: string[] }) => [...r.actions]);
		bases = copy(handling?.legalBases ?? []);
		withheld = (app?.withheldDocuments ?? []).map((w) => ({ ...w }));
		askFines = trips?.askFines ?? false;
	});
	const risk = $derived(src?.risk ? normaliseRisk(src.risk) : null);
	const language = $derived(page.data.locale === 'ar' ? 'ar' : 'en');
	const documentName = (code: string) => {
		const d = data.choices.documents.find((x) => x.code === code);
		return d ? (d.label[language] ?? d.label.en ?? code) : code;
	};
	const others = $derived([...new Set([...(data.legalBasis?.members ?? []), ...withheld.map((w) => w.destination)])].filter((c) => c && c !== page.data.country).sort());
	/** The published ones, plus the one chosen before in case it is no longer offered. */
	const named = (list: { code: string; name: string }[], current: string | null | undefined) => (current && !list.some((w) => w.code === current) ? [...list, { code: current, name: current }] : list);
	const variant = (s: SettingsVersion['status']) => (s === 'Active' ? 'success' : s === 'Draft' || s === 'AwaitingActivation' ? 'warning' : 'secondary');
	const field = inputClass;
	const zones = Intl.supportedValuesOf('timeZone');
</script>

{#snippet chosen(name: string, label: string, help: string, none: string, list: { code: string; name: string }[], value: string | null | undefined)}
	<Label>{label}
		<select {name} class={field} value={value ?? ''} disabled={!editable}>
			<option value="">{none}</option>
			{#each named(list, value) as w (w.code)}<option value={w.code}>{w.name}{w.name === w.code ? '' : ` (${w.code})`}</option>{/each}
		</select>
		<span class="font-normal text-muted-foreground">{help}</span>
	</Label>
{/snippet}

<div class="grid gap-4">
	<PageHeader title={t('nav.settings')} subtitle={t('set.description')} icon={Settings2}>
		{#snippet actions()}
			{#if data.versions.length}
				<select class={cn(field, 'w-auto max-w-72')} aria-label={t('set.version')} value={fresh ? '' : selected?.id} onchange={(e) => { if (!choose(e.currentTarget.value)) e.currentTarget.value = fresh ? '' : (selected?.id ?? ''); }}>
					{#if fresh}<option value="">{t('set.new')}</option>{/if}
					{#each data.versions as v (v.id)}<option value={v.id}>v{v.versionNumber} {v.name} ({status(v.status)})</option>{/each}
				</select>
			{/if}
			<Button size="sm" disabled={fresh} onclick={() => choose(null)}><Plus class="size-4" />{t('set.new')}</Button>
		{/snippet}
	</PageHeader>

	{#if selected || fresh}
		<form bind:this={formElement} id="settings" method="POST" action="?/save" class="grid gap-4" use:enhance={() => async ({ update }) => update({ reset: false })} oninput={() => touch()} onchange={() => touch()}>
			<input type="hidden" name="id" value={fresh ? '' : selected?.id} />
			<Card class="gap-3 p-4 sm:p-4">
				<div class="flex flex-wrap items-center gap-3">
					<input name="name" required maxlength="100" class={cn(field, 'w-auto min-w-48 flex-1 font-semibold')} aria-label={t('set.name')} placeholder={t('set.name')} value={fresh ? '' : selected?.name} disabled={!editable} />
					<input name="description" maxlength="500" class={cn(field, 'w-auto min-w-48 flex-[2]')} aria-label={t('des.description')} placeholder={t('des.description')} value={fresh ? '' : (selected?.description ?? '')} disabled={!editable} />
					{#if selected && !fresh}<Badge variant={variant(selected.status)}>{status(selected.status)}</Badge>{/if}
				</div>
				{#if selected?.status === 'Active' && !fresh}<Alert>{t('set.activeHelp', { who: selected.activatedBy ?? '', when: f.dateTime(selected.activatedAt) })}</Alert>{/if}
			</Card>

			<div role="tablist" aria-label={t('nav.settings')} class="flex gap-1 overflow-x-auto border-b">
				{#each settingsTabs as key (key)}
					<button type="button" role="tab" id="tab-{key}" aria-selected={tab === key} aria-controls="panel-{key}" class={cn('-mb-px flex shrink-0 items-center gap-2 border-b-2 border-transparent px-3 py-2 text-sm font-medium text-muted-foreground hover:text-foreground', tab === key && 'border-primary text-foreground')} onclick={() => open(key)}>
						{t(`set.tab.${key}`)}{#if changed.includes(key)}<span class="size-2 rounded-full bg-warning" title={t('set.changed')}><span class="sr-only">{t('set.changed')}</span></span>{/if}
					</button>
				{/each}
			</div>

			<div role="tabpanel" id="panel-apply" aria-labelledby="tab-apply" data-tab="apply" hidden={tab !== 'apply'}>
				<div class="grid gap-4 md:grid-cols-2">
					<SettingsCard icon={UserCheck} title={t('set.card.accept')} help={t('set.card.acceptHelp')} class="md:col-span-2">
							<Switch name="acceptNonMemberNationals" checked={app?.acceptNonMemberNationals ?? true} disabled={!editable} label={t('set.acceptNonMember')} help={t('set.acceptNonMemberHelp')} />
						<!-- ADR-061 decision 6: travellers not yet confirmed in person at a member border. -->
							<Switch name="acceptPartiallyVerified" checked={app?.acceptPartiallyVerified ?? true} disabled={!editable} label={t('set.acceptPartiallyVerified')} help={t('set.acceptPartiallyVerifiedHelp')} />
							<Switch name="trustOtherConfirmations" checked={app?.trustOtherConfirmations ?? true} disabled={!editable} label={t('set.trustOtherConfirmations')} help={t('set.trustOtherConfirmationsHelp')} />
					</SettingsCard>
					<SettingsCard icon={BookUser} title={t('set.card.passport')} help={t('set.card.passportHelp')}>
							<Label>{t('set.minimumAge')}<Input name="minimumAge" type="number" min={0} max={30} required value={app?.minimumAge ?? 18} disabled={!editable} /></Label>
							<Label>{t('set.minimumPassportValidityMonths')}<Input name="minimumPassportValidityMonths" type="number" min={0} max={24} required value={app?.minimumPassportValidityMonths ?? 6} disabled={!editable} /><span class="font-normal text-muted-foreground">{t('set.onApplicationDay')}</span></Label>
							<Switch name="chipPassportRequired" checked={app?.chipPassportRequired ?? false} disabled={!editable} label={t('set.chipPassportRequired')} help={t('set.chipPassportRequiredHelp')} />
					</SettingsCard>
					<SettingsCard icon={Repeat} title={t('set.card.again')} help={t('set.card.againHelp')}>
							<Label>{t('set.reapplyAfterDays')}<Input name="reapplyAfterDays" type="number" min={0} max={3650} required value={app?.reapplyAfterDays ?? 0} disabled={!editable} /><span class="font-normal text-muted-foreground">{t('set.reapplyAfterDaysHelp')}</span></Label>
							<Label>{t('set.clearanceWindowHours')}<Input name="clearanceWindowHours" type="number" min={1} max={168} required value={app?.clearanceWindowHours ?? 168} disabled={!editable} /><span class="font-normal text-muted-foreground">{t('set.clearanceWindowHoursHelp')}</span></Label>
					</SettingsCard>
				</div>
			</div>

			<div role="tabpanel" id="panel-cases" aria-labelledby="tab-cases" data-tab="cases" hidden={tab !== 'cases'}>
				<div class="grid gap-4 md:grid-cols-2">
					<SettingsCard icon={Timer} title={t('set.card.limits')} help={t('set.card.limitsHelp')}>
							<Label>{t('set.dueHours')}<Input name="defaultDueHours" type="number" min={1} max={8760} value={handling?.defaultDueHours ?? ''} disabled={!editable} /></Label>
							<Label>{t('set.rfiDays')}<Input name="rfiDefaultDays" type="number" min={1} max={30} required value={handling?.rfiDefaultDays ?? 14} disabled={!editable} /></Label>
							<Label>{t('set.claimMinutes')}<Input name="claimIdleMinutes" type="number" min={5} max={43200} value={claimMinutes} disabled={!editable} /><span class="font-normal text-muted-foreground">{t('set.claimMinutesHelp')}</span></Label>
					</SettingsCard>
					<SettingsCard icon={MessageSquare} title={t('set.card.told')} help={t('set.card.toldHelp')}>
							<Switch name="showRefusalReason" checked={app?.showRefusalReason ?? true} disabled={!editable} label={t('set.showRefusalReason')} help={t('set.showRefusalReasonHelp')} />
							<Switch name="travellerNoteFreeText" checked={app?.travellerNoteFreeText ?? true} disabled={!editable} label={t('set.travellerNoteFreeText')} help={t('set.travellerNoteFreeTextHelp')} />
					</SettingsCard>
					<SettingsCard icon={Gavel} title={t('set.decisionReasons')} help={t('set.card.reasonsHelp')} class="md:col-span-2">
						<LabelRows bind:rows={reasons} uses={[{ value: 'grant', label: t('set.reason.grant') }, { value: 'refuse', label: t('set.reason.refuse') }]} single addLabel={t('set.reason.add')} disabled={!editable} onchange={() => touch()} />
							<Switch name="preselectGrantReason" checked={handling?.preselectGrantReason ?? true} disabled={!editable} label={t('set.preselect')} help={t('set.preselectHelp')} />
					</SettingsCard>
					<!-- ADR-094. -->
					<SettingsCard icon={ShieldOff} title={t('set.card.after')} help={t('set.card.afterHelp')} class="md:col-span-2">
						<div class="relative overflow-x-auto">
							<table class="w-full min-w-[32rem] table-fixed text-sm">
								<thead><tr class="text-xs text-muted-foreground"><th class="pb-2 pe-2 text-start font-medium"></th><th class="pb-2 pe-2 text-start font-medium">{t('set.after.officer')}</th><th class="pb-2 pe-2 text-start font-medium">{t('set.after.supervisor')}</th></tr></thead>
								<tbody>
									<tr class="border-t"><th class="py-2 pe-2 text-start font-medium">{t('set.after.suspend')}</th><td class="py-2 pe-2"><select name="officerSuspend" class={field} aria-label={t('set.after.officerSuspend')} value={after.officerSuspend} disabled={!editable}>{#each (['not-allowed', 'needs-approval', 'at-once'] as const) as r (r)}<option value={r}>{t(`set.after.${r}`)}</option>{/each}</select></td><td class="py-2 pe-2"><select name="supervisorSuspend" class={field} aria-label={t('set.after.supervisorSuspend')} value={after.supervisorSuspend} disabled={!editable}>{#each (['needs-approval', 'at-once'] as const) as r (r)}<option value={r}>{t(`set.after.${r}`)}</option>{/each}</select></td></tr>
									<tr class="border-t"><th class="py-2 pe-2 text-start font-medium">{t('set.after.reinstate')}</th><td class="py-2 pe-2"><select name="officerReinstate" class={field} aria-label={t('set.after.officerReinstate')} value={after.officerReinstate} disabled={!editable}>{#each (['not-allowed', 'needs-approval', 'at-once'] as const) as r (r)}<option value={r}>{t(`set.after.${r}`)}</option>{/each}</select></td><td class="py-2 pe-2"><select name="supervisorReinstate" class={field} aria-label={t('set.after.supervisorReinstate')} value={after.supervisorReinstate} disabled={!editable}>{#each (['needs-approval', 'at-once'] as const) as r (r)}<option value={r}>{t(`set.after.${r}`)}</option>{/each}</select></td></tr>
									<tr class="border-t"><th class="py-2 pe-2 text-start font-medium">{t('set.after.revoke')}</th><td class="py-2 pe-2"><select name="officerRevoke" class={field} aria-label={t('set.after.officerRevoke')} value={after.officerRevoke} disabled={!editable}>{#each (['not-allowed', 'needs-approval', 'at-once'] as const) as r (r)}<option value={r}>{t(`set.after.${r}`)}</option>{/each}</select></td><td class="py-2 pe-2"><select name="supervisorRevoke" class={field} aria-label={t('set.after.supervisorRevoke')} value={after.supervisorRevoke} disabled={!editable}>{#each (['needs-approval', 'at-once'] as const) as r (r)}<option value={r}>{t(`set.after.${r}`)}</option>{/each}</select></td></tr>
								</tbody>
							</table>
						</div>
					</SettingsCard>
					<SettingsCard icon={Gavel} title={t('set.statusReasons')} help={t('set.card.statusHelp')} class="md:col-span-2">
						<LabelRows bind:rows={statusReasons} uses={(['suspend', 'revoke', 'reinstate'] as const).map((u) => ({ value: u, label: t(`set.after.${u}`) }))} addLabel={t('set.reason.add')} disabled={!editable} onchange={() => touch()} />
					</SettingsCard>
				</div>
			</div>

			<div role="tabpanel" id="panel-checks" aria-labelledby="tab-checks" data-tab="checks" hidden={tab !== 'checks'}>
				<div class="grid gap-4 md:grid-cols-2">
					<!-- ADR-093: one place for the three workflows; the application's own belongs to the service and is only shown. -->
					<SettingsCard icon={Workflow} title={t('set.card.workflows')} help={t('set.card.workflowsHelp')} class="md:col-span-2">
						<div class="grid gap-4 md:grid-cols-3">
							<div class="grid content-start gap-1.5 text-sm"><span class="font-medium">{t('set.wf.application')}</span>
								{#if data.service}<a class="text-primary hover:underline" href="/workflows/{data.service.id}">{data.service.name}, {t('set.wf.version', { version: data.service.version })}</a>{:else}<span>{t('set.wf.applicationNone')}</span>{/if}
								<span class="text-muted-foreground">{t('set.wf.applicationHelp')}</span>
							</div>
							{@render chosen('screeningWorkflow', t('set.screeningWorkflow'), t('set.screeningHelp'), t('set.screeningNone'), data.choices.workflows, handling?.screeningWorkflow)}
							{@render chosen('tripWorkflow', t('set.wf.trip'), t('set.wf.tripHelp'), t('set.wf.tripNone'), data.choices.workflows.filter((w) => w.forTrips), trips?.workflow)}
						</div>
					</SettingsCard>
					<SettingsCard icon={ScanFace} title={t('set.card.face')} help={t('set.card.faceHelp')}>
						<Label>{t('set.minFace')}<Input name="minFaceMatchConfidence" type="number" min={0} max={1} step="0.01" value={src?.evidence?.minFaceMatchConfidence ?? ''} disabled={!editable} /><span class="font-normal text-muted-foreground">{t('set.minFaceHelp')}</span></Label>
					</SettingsCard>
					<SettingsCard icon={Plane} title={t('set.card.trips')} help={t('set.card.tripsHelp')}>
						<Label>{t('set.trips.clear')}
							<select name="autoClear" class={field} value={trips?.autoClear == null ? 'service' : trips.autoClear ? 'yes' : 'no'} disabled={!editable}>
								{#each (['service', 'yes', 'no'] as const) as k (k)}<option value={k}>{t(`set.trips.clear.${k}`)}</option>{/each}
							</select>
						</Label>
						<Switch name="askFines" bind:checked={askFines} disabled={!editable} label={t('set.trips.fines')} help={t('set.trips.finesHelp')} />
						{#if askFines}
							<Label>{t('set.trips.connection')}
								<select name="finesConnection" class={field} required value={trips?.finesConnection ?? ''} disabled={!editable}>
									<option value="">{t('common.choose')}</option>
									{#each named(data.choices.connections.map((c) => ({ code: c.name, name: c.name })), trips?.finesConnection) as c (c.code)}<option value={c.code}>{c.name}</option>{/each}
								</select>
								<span class="font-normal text-muted-foreground">{t('set.trips.connectionHelp')}</span>
							</Label>
						{/if}
					</SettingsCard>
					<SettingsCard icon={Gauge} title={t('set.risk')} help={t('set.card.riskHelp')} class="md:col-span-2">
						<input type="hidden" name="riskJson" value={JSON.stringify(risk)} />
						{#if risk}
							<dl class="details-grid text-sm">
								<dt class="text-muted-foreground">{t('set.risk.size')}</dt><dd>{t('set.risk.sizeValue', { size: risk.size ?? 5 })}</dd>
								<dt class="text-muted-foreground">{t('set.risk.criteria')}</dt><dd>{risk.criteria.length}</dd>
								<dt class="text-muted-foreground">{t('set.risk.levels')}</dt><dd>{risk.cells ? t('set.risk.painted') : t('set.risk.bands', { medium: risk.mediumFrom, high: risk.highFrom, critical: risk.criticalFrom })}</dd>
							</dl>
						{:else}<p class="text-sm text-muted-foreground">{t('set.risk.none')}</p>{/if}
						<div><a href="/risk-matrix" class={buttonClass('outline', 'sm')}><Radar class="size-4" />{t('set.risk.open')}</a></div>
					</SettingsCard>
				</div>
			</div>

			<div role="tabpanel" id="panel-countries" aria-labelledby="tab-countries" data-tab="countries" hidden={tab !== 'countries'}>
				<div class="grid gap-4 md:grid-cols-2">
					<SettingsCard icon={Share2} title={t('set.card.send')} help={t('set.card.sendHelp')}>
							<Switch name="sendRiskLevel" checked={app?.sendRiskLevel ?? true} disabled={!editable} label={t('set.sendRisk')} help={t('set.sendRiskHelp')} />
					</SettingsCard>
					<SettingsCard icon={ArrowLeftRight} title={t('set.card.requests')} help={t('set.card.requestsHelp')}>
							<Label>{t('set.requestDays')}<Input name="requestResponseDays" type="number" min={1} max={90} required value={handling?.requestResponseDays ?? 10} disabled={!editable} /><span class="font-normal text-muted-foreground">{t('set.requestDaysHelp')}</span></Label>
					</SettingsCard>
					<SettingsCard icon={FileX2} title={t('set.withheld')} help={t('set.withheldHelp')} class="md:col-span-2">
						<div class="grid gap-2">
							{#each withheld as w, i (w)}
								<div class="flex flex-wrap items-center gap-2">
									{#if editable}
										<select class={cn(field, 'w-auto min-w-40 flex-1')} aria-label={t('set.withheld.to')} required bind:value={w.destination}><option value="">{t('set.withheld.to')}</option>{#each others as c (c)}<option value={c}>{country(c)}</option>{/each}</select>
										<select class={cn(field, 'w-auto min-w-40 flex-1')} aria-label={t('set.withheld.document')} required bind:value={w.documentType}><option value="">{t('set.withheld.document')}</option>{#each named(data.choices.documents.map((d) => ({ code: d.code, name: documentName(d.code) })), w.documentType) as d (d.code)}<option value={d.code}>{d.name}</option>{/each}</select>
										<Button type="button" variant="ghost" size="icon" aria-label={t('set.reason.remove')} title={t('set.reason.remove')} onclick={() => (withheld.splice(i, 1), touch())}><Trash2 class="size-4" /></Button>
									{:else}<span class="text-sm">{t('set.withheld.row', { document: documentName(w.documentType), country: country(w.destination) })}</span>{/if}
								</div>
							{:else}<p class="text-sm text-muted-foreground">{t('set.withheld.none')}</p>{/each}
							{#if editable}<div><Button type="button" variant="outline" size="sm" onclick={() => (withheld.push({ destination: '', documentType: '' }), touch())}><Plus class="size-4" />{t('set.withheld.add')}</Button></div>{/if}
						</div>
					</SettingsCard>
					<SettingsCard icon={Gavel} title={t('set.legalBases')} help={t('set.card.basesHelp')} class="md:col-span-2">
						<LabelRows bind:rows={bases} addLabel={t('set.bases.add')} disabled={!editable} onchange={() => touch()} />
					</SettingsCard>
				</div>
			</div>

			<div role="tabpanel" id="panel-look" aria-labelledby="tab-look" data-tab="look" hidden={tab !== 'look'}>
				<div class="grid gap-4 xl:grid-cols-[minmax(0,1fr)_20rem]">
					<div class="grid content-start gap-4">
						<SettingsCard icon={Type} title={t('set.card.names')} help={t('set.card.namesHelp')}>
							<div class="grid gap-4 sm:grid-cols-2">
							<Label>{t('set.title')}<input name="title" maxlength="60" class={field} bind:value={b.title} disabled={!editable} /></Label>
							<Label>{t('set.titleAr')}<input name="titleAr" dir="rtl" maxlength="60" class={field} bind:value={b.titleAr} disabled={!editable} /></Label>
							<Label>{t('set.slogan')}<input name="slogan" maxlength="140" class={field} bind:value={b.slogan} disabled={!editable} /></Label>
							<Label>{t('set.sloganAr')}<input name="sloganAr" dir="rtl" maxlength="140" class={field} bind:value={b.sloganAr} disabled={!editable} /></Label>
							</div>
						</SettingsCard>
						<SettingsCard icon={Palette} title={t('set.card.colours')} help={t('set.coloursHelp')}>
							<div class="grid gap-4 sm:grid-cols-2">
							{#each [['primary', 'set.primary'], ['accent', 'set.accent'], ['sidebar', 'set.sidebar']] as [key, label] (key)}
								<Label>{t(label)}
									<span class="flex items-center gap-2"><input type="color" class="h-10 w-12 shrink-0 rounded-lg border bg-card p-1 md:h-9" bind:value={b[key as 'primary']} disabled={!editable} /><input name={key} class={cn(field, 'flex-1 font-mono')} pattern={'#[0-9a-fA-F]{6}'} title={t('set.colourFormat')} bind:value={b[key as 'primary']} disabled={!editable} /></span>
								</Label>
							{/each}
							<div class="flex flex-wrap items-center gap-3 sm:col-span-2">
								<Button type="button" variant="outline" size="sm" disabled={!editable || usesFlag} onclick={() => ((b.primary = flag.primary), (b.accent = flag.accent), (b.sidebar = flag.sidebar))}><Flag class="size-4" />{t('set.useFlag')}</Button>
								<span class="text-xs text-muted-foreground">{t(usesFlag ? 'set.flagInUse' : 'set.coloursHelp')}</span>
							</div>
							<Label>{t('set.backdrop')}
								<select name="loginBackdrop" class={field} bind:value={b.loginBackdrop} disabled={!editable}>
									{#each ['aurora', 'globe', 'plain'] as k (k)}<option value={k}>{t(`set.backdrop.${k}`)}</option>{/each}
								</select>
							</Label>
							<Label>{t('set.logo')}
								<input type="file" accept="image/png,image/webp,image/svg+xml" class={inputClass} onchange={readLogo} disabled={!editable} />
								<input type="hidden" name="logo" value={b.logo} />
							</Label>
							</div>
						</SettingsCard>
					</div>
					<SettingsCard icon={ScanFace} title={t('set.card.preview')} help={t('set.card.previewHelp')}>
							<!-- Preview of both portals with these colours, adjusted for contrast as the pages do it. -->
							<div class="content-start overflow-hidden rounded-xl border bg-card shadow-soft" style={previewStyle}>
								<FlagRibbon class="h-1.5" />
								<div class="flex items-center gap-2 border-b bg-sidebar px-3 py-2 text-sidebar-foreground">
									{#if b.logo}<img src={b.logo} alt="" class="size-7 rounded object-contain" />{:else}<BrandMark class="size-7" />{/if}
									<span class="text-sm font-semibold">{(page.data.locale === 'ar' ? b.titleAr : b.title) || 'VNTI'}</span>
								</div>
								<div class="grid gap-3 p-3">
									<span class="flex items-center gap-2 rounded-lg bg-sidebar-accent px-3 py-2 text-xs font-medium text-sidebar-accent-foreground"><Globe2 class="size-4" />{t('nav.applications')}</span>
									<p class="text-xs text-muted-foreground">{(page.data.locale === 'ar' ? b.sloganAr : b.slogan) || t('set.previewSlogan')}</p>
									<span class="flex items-center gap-3">
										<span class="rounded-md bg-primary px-3 py-1.5 text-xs font-medium text-primary-foreground">{t('set.previewButton')}</span>
										<span class="text-xs font-medium text-primary underline">{t('set.previewLink')}</span>
									</span>
									<span class="h-1.5 w-24 rounded-full" style:background="var(--brand-accent)"></span>
								</div>
							</div>
					</SettingsCard>
				</div>
			</div>

			<div role="tabpanel" id="panel-general" aria-labelledby="tab-general" data-tab="general" hidden={tab !== 'general'}>
				<SettingsCard icon={Clock} title={t('set.timeZone')} help={t('set.card.zoneHelp')}>
					<Label class="max-w-md">{t('set.timeZone')}<input name="timeZone" class={field} placeholder="America/Jamaica" list="zones" value={handling?.timeZone ?? ''} disabled={!editable} /><span class="font-normal text-muted-foreground">{t('set.timeZoneHelp')}</span></Label>
					<datalist id="zones">{#each zones as z (z)}<option value={z}></option>{/each}</datalist>
				</SettingsCard>
			</div>

			<input type="hidden" name="decisionReasonsJson" value={JSON.stringify(withCodes(reasons))} />
			<input type="hidden" name="statusReasonsJson" value={JSON.stringify(withCodes(statusReasons))} />
			<input type="hidden" name="legalBasesJson" value={JSON.stringify(withCodes(bases))} />
			<input type="hidden" name="withheldJson" value={JSON.stringify(withheld)} />
		</form>

		{#if tab === 'checks' && data.carrierPolicy}
			{@const cp = data.carrierPolicy.current}
			<!-- FR-CRE-012 (moved here from Verifiers): saved and published on its own, not with a version. -->
			<SettingsCard icon={Plane} title={t('carrier.title')} help={t('carrier.description')}>
				{#if cp}<p class="text-sm">{t('carrier.current', { version: cp.version, target: cp.availabilityTargetPercent, fallback: t(`carrier.fallback.${cp.fallback}`), by: cp.createdBy, when: f.dateTime(cp.createdAt) })}</p>{/if}
				<form method="POST" action="?/carrierPolicy" class="grid gap-4" use:enhance={() => async ({ update }) => update({ reset: false })}>
					<div class="grid gap-4 sm:grid-cols-2">
						<Label>{t('carrier.target')}<Input name="availabilityTargetPercent" type="number" step="0.01" min={data.carrierPolicy.minimumAvailabilityPercent} max="100" required value={String(cp?.availabilityTargetPercent ?? data.carrierPolicy.minimumAvailabilityPercent)} /></Label>
						<Label>{t('carrier.fallback')}<Select name="fallback" value={cp?.fallback}>{#each data.carrierPolicy.fallbacks as fb (fb)}<option value={fb}>{t(`carrier.fallback.${fb}`)}</option>{/each}</Select></Label>
					</div>
					<Label>{t('carrier.instructions')}<Textarea name="instructions" required maxlength={2000} value={cp?.instructions ?? ''} dir="auto" /></Label>
					<Label>{t('carrier.contact')}<Input name="contact" maxlength={300} value={cp?.contact ?? ''} dir="auto" /></Label>
					<div><Button type="submit" variant="outline">{t('carrier.save')}</Button></div>
				</form>
			</SettingsCard>
		{/if}
	{:else}
		<div class="grid place-items-center rounded-xl border border-dashed p-6 text-sm text-muted-foreground">{t('set.none')}</div>
	{/if}

	{#if tab === 'general' || (!selected && !fresh)}
		<LegalBasisPanel legalBasis={data.legalBasis} {t} />
		<SettingsCard icon={Landmark} title={t('set.governance')} help={t('set.governanceHelp')}>
			{#if data.retention}
				<dl class="details-grid text-sm">
					{#each data.retention.categories as c (c.category)}
						<dt class="text-muted-foreground">{t(`set.retention.${c.category}`)}</dt><dd>{c.days === null ? t('set.retention.always') : t('set.retention.days', { days: c.days })}</dd>
					{/each}
				</dl>
			{/if}
		</SettingsCard>
	{/if}

	{#if selected || fresh}
		<div class="sticky bottom-0 z-10 flex flex-wrap items-center gap-2 rounded-xl border bg-card p-3 shadow-soft">
			<span class="me-auto text-sm text-muted-foreground">{editable ? t('set.bar.draft') : selected?.status === 'AwaitingActivation' && selected.submittedBy === data.me ? t('set.waiting') : t('set.bar.locked')}</span>
			{#if selected && !fresh}
				<form method="POST" action="?/duplicate" use:enhance><input type="hidden" name="id" value={selected.id} /><Button type="submit" variant="outline"><Copy class="size-4" />{t('set.duplicate')}</Button></form>
				{#if selected.status === 'Draft'}
					<form method="POST" action="?/submit" use:enhance><input type="hidden" name="id" value={selected.id} /><Button type="submit" variant="outline" disabled={changed.length > 0} title={changed.length ? t('set.saveFirst') : undefined}><Send class="size-4" />{t('set.submit')}</Button></form>
				{:else if selected.status === 'AwaitingActivation' && selected.submittedBy !== data.me}
					<Button variant="outline" onclick={() => (returning = true)}><Undo2 />{t('prod.return')}</Button>
					<form method="POST" action="?/activate" use:enhance><input type="hidden" name="id" value={selected.id} /><Button type="submit"><CheckCheck class="size-4" />{t('set.activate')}</Button></form>
				{/if}
			{/if}
			{#if editable}<Button type="submit" form="settings" onclick={checkTabs}><Save class="size-4" />{t('set.saveAll')}</Button>{/if}
		</div>
	{/if}
</div>

<FormDialog bind:open={returning} title={t('prod.return')} description={selected ? `v${selected.versionNumber} ${selected.name}` : ''} action="?/return" hidden={{ id: selected?.id }} submitLabel={t('prod.return')} cancelLabel={t('ui.cancel')}>
	<Label>{t('common.reason')}<Textarea name="reason" required rows={3} /></Label>
</FormDialog>
