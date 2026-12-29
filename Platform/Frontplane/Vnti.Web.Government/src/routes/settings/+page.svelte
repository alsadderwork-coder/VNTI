<script lang="ts">
	import { inputClass } from '@vnti/ui/input.svelte';
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Input from '@vnti/ui/input.svelte';
	import { enhance } from '@vnti/ui/enhance';
	import { page } from '$app/state';
	import { toast } from 'svelte-sonner';
	import { Settings2, Plus, Copy, Send, CheckCheck, Undo2, Palette, Timer, ScanFace, Landmark, Globe2, Gauge, Gavel, Flag } from '@lucide/svelte';
	import RiskMatrixEditor, { emptyRisk, normaliseRisk, type RiskMatrix } from '#lib/settings/RiskMatrixEditor.svelte';
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import LegalBasisPanel from '#lib/products/LegalBasisPanel.svelte';
	import { brandingStyle, coloursOf } from '@vnti/ui/branding';
	import { flagOf } from '@vnti/ui/flag-colours';
	import FlagRibbon from '@vnti/ui/flag-ribbon.svelte';
	import BrandMark from '@vnti/ui/brand-mark.svelte';
	import { cn } from '@vnti/ui/utils';
	import { i18n } from '#lib/i18n.js';
	import type { SettingsVersion } from './+page.server.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, status } = $derived(i18n(page.data.locale));

	let selectedId = $state<string | null>(null);
	let fresh = $state(false);
	let returning = $state(false);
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
		if (form?.error) toast.error(form.error);
		else if (form?.done) {
			toast.success(form.done);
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
	// ADR-049: the risk matrix is edited as state and sent as JSON.
	let riskMatrix = $state<RiskMatrix>(emptyRisk());
	$effect(() => {
		const src = fresh ? null : selected?.body.risk;
		riskMatrix = src ? normaliseRisk(src) : emptyRisk();
	});
	// ADR-063 (walkthrough item 13): the decision reason list; a new draft starts from the active version's list.
	type Reason = { code: string; outcome: 'grant' | 'refuse'; label: Record<string, string> };
	let reasons = $state<Reason[]>([]);
	$effect(() => {
		const src = (fresh ? active : selected)?.body.caseHandling?.decisionReasons ?? [];
		reasons = src.map((r) => ({ code: r.code, outcome: r.outcome, label: { ...r.label } }));
	});
	const appPrefs = $derived(fresh ? null : selected?.body.applications);
	// OP items 1, 7, 11, 13, 18, 22: a new draft starts from the active version's values.
	const handling = $derived((fresh ? active : selected)?.body.caseHandling);
	const legalText = $derived((handling?.legalBases ?? []).map((l) => [l.code, l.label.en ?? '', l.label.ar ?? ''].join(' | ')).join('\n'));
	const statusText = $derived((handling?.statusReasons ?? []).map((r) => [r.code, r.actions.join(','), r.label.en ?? '', r.label.ar ?? ''].join(' | ')).join('\n'));
	const withheldText = $derived((appPrefs?.withheldDocuments ?? []).map((w) => `${w.destination}:${w.documentType}`).join('\n'));
	const variant = (s: SettingsVersion['status']) => (s === 'Active' ? 'success' : s === 'Draft' || s === 'AwaitingActivation' ? 'warning' : 'secondary');
	const field = inputClass;
</script>

<div class="grid gap-4">
	<PageHeader title={t('nav.settings')} subtitle={t('set.description')} icon={Settings2}>
		{#snippet actions()}<Button size="sm" onclick={() => ((fresh = true), (selectedId = null))}><Plus class="size-4" />{t('set.new')}</Button>{/snippet}
	</PageHeader>
	<LegalBasisPanel legalBasis={data.legalBasis} {t} />

	<div class="grid gap-4 lg:grid-cols-[17rem_minmax(0,1fr)]">
		<div class="grid content-start gap-2 stagger">
			{#each data.versions as v (v.id)}
				<button type="button" class={cn('grid gap-1 rounded-xl border bg-card p-3 text-start shadow-soft transition-colors hover:border-primary/50', selected?.id === v.id && !fresh && 'border-primary bg-primary/5')} onclick={() => ((selectedId = v.id), (fresh = false))}>
					<div class="flex flex-wrap items-center gap-2"><span class="font-medium">v{v.versionNumber} {v.name}</span><Badge variant={variant(v.status)}>{status(v.status)}</Badge></div>
					<span class="text-xs text-muted-foreground">{f.dateTime(v.activatedAt ?? v.createdAt)}</span>
				</button>
			{:else}
				<p class="text-sm text-muted-foreground">{t('set.none')}</p>
			{/each}
		</div>

		<div class="grid content-start gap-4">
			{#if selected || fresh}
				<form method="POST" action="?/save" use:enhance={() => async ({ update }) => update({ reset: false })} class="grid gap-4">
					<input type="hidden" name="id" value={fresh ? '' : selected?.id} />
					<Card class="p-4 sm:p-4">
						<div class="flex flex-wrap items-center gap-3">
							<input name="name" required maxlength="100" class={cn(field, 'w-auto min-w-48 flex-1 font-semibold')} aria-label={t('set.name')} placeholder={t('set.name')} value={fresh ? '' : selected?.name} disabled={!editable} />
							{#if selected && !fresh}<Badge variant={variant(selected.status)}>{status(selected.status)}</Badge>{/if}
						</div>
						<input name="description" maxlength="500" class={field} aria-label={t('des.description')} placeholder={t('des.description')} value={fresh ? '' : (selected?.description ?? '')} disabled={!editable} />
						{#if selected?.status === 'Active'}<Alert>{t('set.activeHelp', { who: selected.activatedBy ?? '', when: f.dateTime(selected.activatedAt) })}</Alert>{/if}
					</Card>

					<Card class="p-4 sm:p-4">
						<h2 class="flex items-center gap-3 font-semibold"><span class="flex size-9 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary"><Palette class="size-4" /></span>{t('set.branding')}</h2>
						<div class="grid gap-4 xl:grid-cols-[minmax(0,1fr)_18rem]">
							<div class="grid content-start gap-4 sm:grid-cols-2">
								<Label>{t('set.title')}<input name="title" maxlength="60" class={field} bind:value={b.title} disabled={!editable} /></Label>
								<Label>{t('set.titleAr')}<input name="titleAr" dir="rtl" maxlength="60" class={field} bind:value={b.titleAr} disabled={!editable} /></Label>
								<Label>{t('set.slogan')}<input name="slogan" maxlength="140" class={field} bind:value={b.slogan} disabled={!editable} /></Label>
								<Label>{t('set.sloganAr')}<input name="sloganAr" dir="rtl" maxlength="140" class={field} bind:value={b.sloganAr} disabled={!editable} /></Label>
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
						</div>
					</Card>

					<div class="grid gap-4 md:grid-cols-2">
						<Card class="p-4 sm:p-4">
							<h2 class="flex items-center gap-3 font-semibold"><span class="flex size-9 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary"><Timer class="size-4" /></span>{t('set.caseHandling')}</h2>
							<Label>{t('set.dueHours')}<input name="defaultDueHours" type="number" min="1" max="8760" class={field} value={fresh ? '' : (selected?.body.caseHandling?.defaultDueHours ?? '')} disabled={!editable} /></Label>
							<Label>{t('set.rfiDays')}<input name="rfiDefaultDays" type="number" min="1" max="30" class={field} value={fresh ? 14 : (selected?.body.caseHandling?.rfiDefaultDays ?? 14)} disabled={!editable} /></Label>
							<Label>{t('set.timeZone')}<input name="timeZone" class={field} placeholder="America/Jamaica" value={handling?.timeZone ?? ''} disabled={!editable} /><span class="font-normal text-muted-foreground">{t('set.timeZoneHelp')}</span></Label>
							<Label>{t('set.claimIdleHours')}<input name="claimIdleHours" type="number" min="1" max="720" class={field} value={handling ? (handling.claimIdleHours ?? '') : 8} disabled={!editable} /><span class="font-normal text-muted-foreground">{t('set.claimIdleHelp')}</span></Label>
							<Label>{t('set.screeningWorkflow')}
								<select name="screeningWorkflow" class={field} value={handling?.screeningWorkflow ?? ''} disabled={!editable}>
									<option value="">{t('set.screeningNone')}</option>
									{#each data.screeningChoices as [code, name] (code)}<option value={code}>{name} ({code})</option>{/each}
								</select>
								<span class="font-normal text-muted-foreground">{t('set.screeningHelp')}</span>
							</Label>
							<Label>{t('set.requestDays')}<input name="requestResponseDays" type="number" min="1" max="90" class={field} value={handling?.requestResponseDays ?? 10} disabled={!editable} /><span class="font-normal text-muted-foreground">{t('set.requestDaysHelp')}</span></Label>
						</Card>
						<Card class="p-4 sm:p-4">
							<h2 class="flex items-center gap-3 font-semibold"><span class="flex size-9 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary"><ScanFace class="size-4" /></span>{t('set.evidence')}</h2>
							<Label>{t('set.minFace')}<input name="minFaceMatchConfidence" type="number" min="0" max="1" step="0.01" class={field} value={fresh ? '' : (selected?.body.evidence?.minFaceMatchConfidence ?? '')} disabled={!editable} />
								<span class="font-normal text-muted-foreground">{t('set.minFaceHelp')}</span>
							</Label>
						</Card>
					</div>

					<Card class="p-4 sm:p-4">
						<h2 class="flex items-center gap-3 font-semibold"><span class="flex size-9 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary"><Gavel class="size-4" /></span>{t('set.lookups')}</h2>
						<p class="text-sm text-muted-foreground">{t('set.lookupsHelp')}</p>
						<div class="grid gap-4 md:grid-cols-2">
							<Label>{t('set.legalBases')}<Textarea name="legalBases" rows={5} class="font-mono text-xs" value={legalText} disabled={!editable} /></Label>
							<Label>{t('set.statusReasons')}<Textarea name="statusReasons" rows={5} class="font-mono text-xs" value={statusText} disabled={!editable} /></Label>
						</div>
					</Card>
					<Card class="p-4 sm:p-4">
						<h2 class="flex items-center gap-3 font-semibold"><span class="flex size-9 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary"><Gavel class="size-4" /></span>{t('set.decisionReasons')}</h2>
						<p class="text-sm text-muted-foreground">{t('set.decisionReasonsHelp')}</p>
						<div class="grid gap-2">
							{#each reasons as r, i (i)}
								<div class="grid gap-2 rounded-lg border p-3 md:grid-cols-[10rem_8rem_minmax(0,1fr)_minmax(0,1fr)_auto] md:items-end">
									<Label>{t('set.reason.code')}<input class={field} bind:value={r.code} pattern="[a-z0-9\-]{'{1,40}'}" required disabled={!editable} /></Label>
									<Label>{t('set.reason.outcome')}<select class={field} bind:value={r.outcome} disabled={!editable}><option value="grant">{t('set.reason.grant')}</option><option value="refuse">{t('set.reason.refuse')}</option></select></Label>
									<Label>{t('set.reason.labelEn')}<input class={field} bind:value={r.label.en} maxlength={200} required disabled={!editable} /></Label>
									<Label>{t('set.reason.labelAr')}<input class={field} dir="rtl" bind:value={r.label.ar} maxlength={200} disabled={!editable} /></Label>
									{#if editable}<Button type="button" variant="ghost" size="sm" onclick={() => reasons.splice(i, 1)}>{t('set.reason.remove')}</Button>{/if}
								</div>
							{/each}
							{#if editable}<div><Button type="button" variant="outline" size="sm" onclick={() => reasons.push({ code: '', outcome: 'refuse', label: { en: '', ar: '' } })}><Plus class="size-4" />{t('set.reason.add')}</Button></div>{/if}
						</div>
					</Card>
					<Card class="p-4 sm:p-4">
						<h2 class="flex items-center gap-3 font-semibold"><span class="flex size-9 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary"><Globe2 class="size-4" /></span>{t('set.applications')}</h2>
						<p class="text-sm text-muted-foreground">{t('set.applicationsHelp')}</p>
						<label class="flex items-start gap-2 text-sm"><input type="checkbox" name="acceptNonMemberNationals" class="mt-1" checked={appPrefs?.acceptNonMemberNationals ?? true} disabled={!editable} />{t('set.acceptNonMember')}</label>
						<!-- ADR-061 decision 6: travellers not yet confirmed in person at a member border. -->
						<label class="flex items-start gap-2 text-sm"><input type="checkbox" name="acceptPartiallyVerified" class="mt-1" checked={appPrefs?.acceptPartiallyVerified ?? true} disabled={!editable} /><span>{t('set.acceptPartiallyVerified')}<span class="block text-muted-foreground">{t('set.acceptPartiallyVerifiedHelp')}</span></span></label>
						<label class="flex items-start gap-2 text-sm"><input type="checkbox" name="trustOtherConfirmations" class="mt-1" checked={appPrefs?.trustOtherConfirmations ?? true} disabled={!editable} /><span>{t('set.trustOtherConfirmations')}<span class="block text-muted-foreground">{t('set.trustOtherConfirmationsHelp')}</span></span></label>
						<div class="grid gap-4 sm:grid-cols-2">
							<Label>{t('set.reapplyAfterDays')}<Input name="reapplyAfterDays" type="number" min={0} max={3650} value={appPrefs?.reapplyAfterDays ?? 0} disabled={!editable} />
								<span class="font-normal text-muted-foreground">{t('set.reapplyAfterDaysHelp')}</span>
							</Label>
							<!-- ADR-063 (walkthrough items 8, 13, 14, 15): this country's own rules, checked by the home service before payment. -->
							<Label>{t('set.minimumAge')}<Input name="minimumAge" type="number" min={0} max={30} required value={appPrefs?.minimumAge ?? 18} disabled={!editable} />
								<span class="font-normal text-muted-foreground">{t('set.minimumAgeHelp')}</span>
							</Label>
							<Label>{t('set.minimumPassportValidityMonths')}<Input name="minimumPassportValidityMonths" type="number" min={0} max={24} required value={appPrefs?.minimumPassportValidityMonths ?? 6} disabled={!editable} />
								<span class="font-normal text-muted-foreground">{t('set.minimumPassportValidityMonthsHelp')}</span>
							</Label>
							<Label>{t('set.clearanceWindowHours')}<Input name="clearanceWindowHours" type="number" min={1} max={168} required value={appPrefs?.clearanceWindowHours ?? 168} disabled={!editable} />
								<span class="font-normal text-muted-foreground">{t('set.clearanceWindowHoursHelp')}</span>
							</Label>
						</div>
						<label class="flex items-start gap-2 text-sm"><input type="checkbox" name="chipPassportRequired" class="mt-1" checked={appPrefs?.chipPassportRequired ?? false} disabled={!editable} /><span>{t('set.chipPassportRequired')}<span class="block text-muted-foreground">{t('set.chipPassportRequiredHelp')}</span></span></label>
						<label class="flex items-start gap-2 text-sm"><input type="checkbox" name="showRefusalReason" class="mt-1" checked={appPrefs?.showRefusalReason ?? true} disabled={!editable} /><span>{t('set.showRefusalReason')}<span class="block text-muted-foreground">{t('set.showRefusalReasonHelp')}</span></span></label>
						<label class="flex items-start gap-2 text-sm"><input type="checkbox" name="travellerNoteFreeText" class="mt-1" checked={appPrefs?.travellerNoteFreeText ?? true} disabled={!editable} /><span>{t('set.travellerNoteFreeText')}<span class="block text-muted-foreground">{t('set.travellerNoteFreeTextHelp')}</span></span></label>
						<Label>{t('set.withheld')}<Textarea name="withheldDocuments" rows={3} class="font-mono" value={withheldText} disabled={!editable} placeholder="JM:bank-statement" />
							<span class="font-normal text-muted-foreground">{t('set.withheldHelp')}</span>
						</Label>
					</Card>

					<Card class="p-4 sm:p-4">
						<h2 class="flex items-center gap-3 font-semibold"><span class="flex size-9 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary"><Gauge class="size-4" /></span>{t('set.risk')}</h2>
						<p class="text-sm text-muted-foreground">{t('set.riskHelp')} <a href="/risk-matrix" class="text-primary hover:underline">{t('set.riskBuilder')}</a></p>
						<input type="hidden" name="riskJson" value={JSON.stringify(riskMatrix)} />
						<input type="hidden" name="decisionReasonsJson" value={JSON.stringify(reasons)} />
						{#if data.catalogue}
							<RiskMatrixEditor bind:matrix={riskMatrix} facts={data.catalogue.facts} operators={data.catalogue.operators} locale={page.data.locale === 'ar' ? 'ar' : 'en'} {t} readonly={!editable} />
						{/if}
					</Card>
					{#if editable}<Button type="submit" class="justify-self-start">{t('prod.save')}</Button>{/if}
				</form>

				{#if selected && !fresh}
					<div class="flex flex-wrap gap-2">
						{#if selected.status === 'Draft'}
							<form method="POST" action="?/submit" use:enhance><input type="hidden" name="id" value={selected.id} /><Button type="submit" variant="outline"><Send class="size-4" />{t('set.submit')}</Button></form>
						{:else if selected.status === 'AwaitingActivation'}
							{#if selected.submittedBy === data.me}<span class="self-center text-sm text-muted-foreground">{t('set.waiting')}</span>{:else}
								<form method="POST" action="?/activate" use:enhance><input type="hidden" name="id" value={selected.id} /><Button type="submit"><CheckCheck class="size-4" />{t('set.activate')}</Button></form>
								<Button variant="outline" onclick={() => (returning = true)}><Undo2 />{t('prod.return')}</Button>
							{/if}
						{/if}
						<form method="POST" action="?/duplicate" use:enhance><input type="hidden" name="id" value={selected.id} /><Button type="submit" variant="outline"><Copy class="size-4" />{t('set.duplicate')}</Button></form>
					</div>
				{/if}
			{:else}
				<div class="grid place-items-center rounded-xl border border-dashed p-6 text-sm text-muted-foreground">{t('set.none')}</div>
			{/if}

			<Card class="p-4 sm:p-4">
				<h2 class="flex items-center gap-3 font-semibold"><span class="flex size-9 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary"><Landmark class="size-4" /></span>{t('set.governance')}</h2>
				<p class="text-sm text-muted-foreground">{t('set.governanceHelp')}</p>
				{#if data.retention}
					<dl class="details-grid text-sm">
						{#each data.retention.categories as c (c.category)}
							<dt class="text-muted-foreground">{t(`set.retention.${c.category}`)}</dt><dd>{c.days === null ? t('set.retention.always') : t('set.retention.days', { days: c.days })}</dd>
						{/each}
					</dl>
				{/if}
			</Card>
		</div>
	</div>
</div>

<FormDialog bind:open={returning} title={t('prod.return')} description={selected ? `v${selected.versionNumber} ${selected.name}` : ''} action="?/return" hidden={{ id: selected?.id }} submitLabel={t('prod.return')} cancelLabel={t('ui.cancel')}>
	<Label>{t('common.reason')}<Textarea name="reason" required rows={3} /></Label>
</FormDialog>
