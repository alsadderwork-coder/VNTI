<!-- ADR-088 (Ahmad 29 December 2026): one application: its status, then each country once as a closed line, the first approval first (ADR-089). -->
<script lang="ts">
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import { ChevronDown, ChevronLeft, FileText, Plus } from '@lucide/svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import { invalidateAll } from '$app/navigation';
	import { page } from '$app/state';
	import Textarea from '@vnti/ui/textarea.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { enhance } from '$app/forms';
	import type { SubmitFunction } from '$app/forms';
	import { toast } from 'svelte-sonner';
	import { enhance as enhanceBusy } from '@vnti/ui/enhance';
	import ApplicantFormView from '@vnti/ui/applicant-form.svelte';
	import { credentialClaims, statusVariant } from '#lib/index.js';
	import { i18n } from '#lib/i18n.js';
	import { confirmForMs, isConfirming, openPayment } from '#lib/paid.js';
	import { approvalChanges, approvalText, inOrder, moving, renewable, renewalOpens, subVariant } from '#lib/applications.js';
	import Consent from '#lib/ui/Consent.svelte';
	import IdentityProblem from '#lib/profile/IdentityProblem.svelte';
	import Input from '@vnti/ui/input.svelte';
	import { pick } from '@vnti/ui/content-languages';
	import { untrack } from 'svelte';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const sub = $derived(data.submission);
	const lines = $derived(inOrder(sub.applications));
	const { t, country, f, status } = $derived(i18n(data.locale));
	// The payment page returned with the checkout that was just paid; stop waiting for its confirmation after a while.
	let gaveUp = $state(false);
	$effect(() => {
		if (!page.url.searchParams.has('paid')) return;
		const timer = setTimeout(() => (gaveUp = true), confirmForMs);
		return () => clearTimeout(timer);
	});
	const confirming = (checkoutUrl: string | null) => !gaveUp && isConfirming(page.url.searchParams.get('paid'), checkoutUrl);
	const confirmingDraft = (id: string) => sub.applications.some((d) => d.id === id && d.status === 'PaymentRequired' && confirming(d.checkoutUrl));
	// Just submitted, and the fee was not ready in time to go straight to the payment page: go there when it is. A fee
	// already due when this page opened (Back from the payment page) stays a button.
	const feeDue = $derived(sub.applications.find((d) => d.status === 'PaymentRequired' && d.checkoutUrl)?.checkoutUrl ?? null);
	const unanswered = $derived(sub.applications.some((d) => ['Draft', 'Submitting', 'Submitted'].includes(d.status)));
	const awaitingFee = untrack(() => data.submitted && !feeDue);
	$effect(() => {
		if (awaitingFee && feeDue) openPayment(feeDue);
	});
	/** Back from the identity check of a renewal, passed or not: the renewal stays open. */
	const checked = $derived(data.identityChecked || (!!form && 'section' in form && form.section === 'identity'));
	const terminal = new Set(['Granted', 'Suspended', 'Refused', 'Withdrawn', 'Revoked', 'NotAccepted']);
	const pending = $derived(sub.applications.some((d) => moving.has(d.status) || confirmingDraft(d.id)));

	/** The traveller has something to do for this country, so its line is open by itself. */
	const needsTraveller = (d: (typeof lines)[number]) =>
		!!d.identityCheckUrl || d.status === 'InformationRequested' || d.status === 'RequiresRelink' || (d.status === 'PaymentRequired' && !!d.checkoutUrl && !confirmingDraft(d.id));
	/** Lines the traveller opened or closed: they stay so while the page refreshes. A new question starts afresh (ADR-092). */
	let turned = $state<Record<string, boolean>>({});
	const lineKey = (d: (typeof lines)[number]) => `${d.id}:${d.status === 'InformationRequested' ? (d.informationRequest?.id ?? '') : ''}`;
	const isOpen = (d: (typeof lines)[number]) => turned[lineKey(d)] ?? needsTraveller(d);
	const renewal = $derived(renewalOpens(sub));
	const changes = $derived(approvalChanges(sub));

	/** ADR-092: the answer went out, so its line closes; when sending failed everything typed stays. */
	const answering = (d: (typeof lines)[number]): SubmitFunction => () => async ({ result, update }) => {
		const already = result.type === 'failure' && result.data?.code === 'already-answered';
		if (already) await invalidateAll();
		else await update({ reset: false });
		if (result.type !== 'success' && !already) return;
		turned = Object.fromEntries(Object.entries(turned).filter(([key]) => !key.startsWith(d.id)));
		toast.success(t(already ? 'applications.answerSentAlready' : 'applications.answerSent', { country: country(d.destination) }));
	};

	/** The authorisation whose wallet code was just e-mailed. */
	const codeSent = $derived(form && 'walletCodeSent' in form ? form.walletCodeSent : null);

	/** ADR-083: the unpaid application to discard, once confirmed. */
	let discarding = $state(false);

	// Applications move on the destination's side; refresh while any is in progress.
	$effect(() => {
		if (!pending) return;
		const timer = setInterval(() => invalidateAll(), 5000);
		return () => clearInterval(timer);
	});
</script>

<div class="grid gap-4">
	<PageHeader title={t('applications.of', { when: f.date(sub.createdAt) })} icon={FileText}>
		{#snippet actions()}<Button href="/applications" variant="outline"><ChevronLeft class="size-4 rtl:rotate-180" />{t('applications.all')}</Button>{/snippet}
	</PageHeader>

	<!-- Nothing is "submitted" while its first fee is due: then the draft and its Pay button say what to do. -->
	{#if data.submitted && !feeDue}<Alert>{t(unanswered ? 'applications.preparing' : 'applications.submitted')}</Alert>{/if}
	{#if form && 'error' in form && form.error && !('section' in form)}<Alert variant="destructive" formError>{form.error}</Alert>{/if}

	{#each changes as change (change.line.id)}<Alert variant={change.kind === 'reinstated' ? 'default' : 'destructive'}>{approvalText(change, t, country, f.date)}</Alert>{/each}

	<FormDialog bind:open={discarding} title={t('applications.draft.discard')} description={t('applications.draft.discardBody')} action="?/draftDiscard" hidden={{ id: sub.id }} submitLabel={t('applications.draft.discard')} cancelLabel={t('ui.cancel')} variant="destructive" />

	<div class="grid gap-4 rounded-[1.5rem] border bg-card p-4 text-sm shadow-soft sm:p-5">
		<div class="flex flex-wrap items-center gap-2">
			{#if sub.main && sub.subStatus}
				<Badge variant={sub.main === 'Completed' ? 'outline' : 'secondary'}>{t(`status.main.${sub.main}`)}</Badge>
				<Badge variant={subVariant(sub.subStatus) as never}>{sub.applications.some((a) => confirmingDraft(a.id)) ? t('pay.confirming') : t(`status.sub.${sub.subStatus}`)}</Badge>
			{:else}
				<Badge variant={statusVariant(sub.status) as never}>{status(sub.status)}</Badge>
			{/if}
			<span class="font-medium">{t(sub.firstApproval === 'Home' ? 'applications.sub.home' : 'applications.sub.primary', { country: country(sub.firstApprover) })}</span>
			<span class="ms-auto text-xs text-muted-foreground">{f.dateTime(sub.createdAt)}</span>
		</div>
		{#if sub.approvedUntil}<p class="text-xs">{t('applications.sub.approvedUntil', { country: country(sub.firstApprover), when: f.endDate(sub.approvedUntil) })}</p>{/if}
		{#if sub.subStatus === 'Draft' && !sub.applications.some((a) => confirmingDraft(a.id))}
			<Alert title={t('applications.draft.title')}>{t('applications.draft.body')}</Alert>
			<div class="flex flex-wrap gap-2">
				<form method="POST" action="?/draftEdit"><input type="hidden" name="id" value={sub.id} /><Button type="submit" variant="outline" size="sm">{t('applications.draft.edit')}</Button></form>
				<Button type="button" variant="ghost" size="sm" class="text-destructive hover:text-destructive" onclick={() => (discarding = true)}>{t('applications.draft.discard')}</Button>
			</div>
		{/if}
		{#if sub.open}
			{@const due = renewable(sub)}
			{#if due.length}
				<details class="min-w-0 rounded-lg border p-3" open={checked}>
					<summary class="cursor-pointer text-sm font-medium">{t('applications.renew.button')}</summary>
					{#if data.identityCheckDue}
						<!-- ADR-086: a renewal starts with a new identity check, then the countries follow. -->
						<div class="mt-3 grid gap-3">
							<p class="text-xs text-muted-foreground">{t('applications.renew.identity')}</p>
							{#if form && 'section' in form && form.section === 'identity' && 'error' in form && form.error}<IdentityProblem text={form.error} {t} />{:else if data.identityError}<IdentityProblem text={data.identityError} {t} />{/if}
							{#if data.identityCapture}
								<div><Button href={data.identityCapture} variant="outline" size="sm">{t('profile.identity.verify')}</Button></div>
							{:else}
								<form method="POST" action="?/identity" class="grid items-end gap-3 sm:grid-cols-[minmax(0,1fr)_auto]">
									<Label>{t('profile.identity.faceToken')}<Input name="faceToken" required placeholder={t('profile.identity.faceTokenPlaceholder')} /></Label>
									<Button type="submit" variant="outline">{t('profile.identity.verify')}</Button>
								</form>
							{/if}
						</div>
					{:else}
					<form method="POST" action="?/renewApplication" class="mt-3 grid gap-3">
						<input type="hidden" name="id" value={sub.id} />
						<p class="text-xs text-muted-foreground">{t('applications.renew.lead')}</p>
						<div class="grid gap-1.5">
							{#each due as a (a.id)}
								<label class="flex items-start gap-2 text-sm"><input type="checkbox" name="application" value={a.id} checked class="mt-0.5 size-4" /><span>{country(a.destination)} <span class="text-xs text-muted-foreground">{a.status === 'Expired' ? status(a.status) : t('applications.renew.until', { when: f.endDate(a.validUntil) })}</span></span></label>
							{/each}
						</div>
						<Consent locale={data.locale} version={data.termsVersion} />
						<div><Button type="submit" variant="outline" size="sm">{t('applications.renew.button')}</Button></div>
					</form>
					{/if}
				</details>
			{/if}
		{/if}
	</div>

	{#each lines as d (d.id)}
		{@const claims = credentialClaims(d.credentialJws)}
		{@const authz = (claims?.vnti_authz ?? null) as Record<string, unknown> | null}
		<details class="group rounded-panel border bg-card shadow-soft" open={isOpen(d)} ontoggle={(e) => { if (e.currentTarget.open !== isOpen(d)) turned[lineKey(d)] = e.currentTarget.open; }}>
			<summary class="flex min-h-14 cursor-pointer list-none items-center gap-3 rounded-panel px-4 py-3 sm:px-5 [&::-webkit-details-marker]:hidden">
				<h2 class="min-w-0 flex-1 font-semibold">{d.role === 'HomeApproval' ? `${t('applications.homeApproval')} (${country(d.destination)})` : country(d.destination)}</h2>
				<Badge variant={statusVariant(d.status) as never}>{confirmingDraft(d.id) ? t('pay.confirming') : status(d.status)}</Badge>
				<ChevronDown class="size-4 shrink-0 text-muted-foreground transition-transform group-open:rotate-180" aria-hidden="true" />
			</summary>
			<div class="grid gap-4 border-t px-4 py-4 sm:px-5">
				<p class="text-xs text-muted-foreground"><span dir="ltr">{d.applicationNumber ?? t('applications.numberPending')}</span>{d.expedited ? ` · ${t('applications.expedited')}` : ''}{d.priority ? ` · ${t('applications.priority')}` : ''}{d.renewsDraftId ? ` · ${t('applications.renewal')}` : ''} · {t('applications.updated', { when: f.dateTime(d.updatedAt) })}</p>
				{#if d.status === 'Granted' && d.role !== 'HomeApproval'}<div><Button href={`/trips/new?draft=${d.id}`} variant="outline" size="sm"><Plus />{t('trips.new')}</Button></div>{/if}
				{#if d.nextAction && !confirmingDraft(d.id)}<p class="text-sm">{d.nextAction}</p>{/if}
				{#if d.decisionReasonLabel || d.decisionNote}
					<div class="rounded-lg border bg-muted/40 p-3 text-sm">
						{#if d.decisionReasonLabel}<p><span class="font-medium">{t('applications.decisionReason')}</span> {pick(d.decisionReasonLabel, data.locale) ?? d.decisionReason}</p>{/if}
						{#if d.decisionNote}<p class="mt-1 whitespace-pre-line">{t('applications.decisionNote', { note: d.decisionNote })}</p>{/if}
					</div>
				{/if}

				<!-- A country that charges nothing shows no fee lines and no total. -->
				{#if d.quote && d.quote.total > 0}
					<div class="rounded-lg border p-3 text-sm">
						{#each d.quote.lines as line (line.code)}
							<div class="flex justify-between gap-3"><span class="min-w-0">{line.label}{#if line.exempted} ({t('quote.exempt')}){/if}</span><span>{f.money(line.amount, d.quote.currency)}</span></div>
						{/each}
						<div class="mt-1 flex justify-between border-t pt-1 font-medium"><span>{t('applications.total')}</span><span>{f.money(d.quote.total, d.quote.currency)}</span></div>
					</div>
				{/if}

				{#if data.sent.some((x) => x.draftId === d.id)}
					<div class="rounded-lg border p-3 text-sm">
						<div class="mb-1 font-medium">{t('applications.documents')}</div>
						{#each data.sent.filter((x) => x.draftId === d.id) as doc (doc.id)}
							<div class="flex flex-wrap justify-between gap-x-3 text-xs"><span dir="auto" class="min-w-0 break-all">{doc.fileName}</span><span class="text-muted-foreground">{doc.sentAt ? f.dateTime(doc.sentAt) : ''}</span></div>
						{/each}
					</div>
				{/if}

				{#if d.identityCheckUrl}
					<div class="grid gap-2 rounded-lg border border-primary/40 bg-primary/5 p-3 text-sm">
						<span>{t('applications.identityCheck', { destination: d.destination })}</span>
						<!-- Ahmad 22 December 2026: the provider's page sends the traveller back here when the check is done. -->
						<div><Button href={`${d.identityCheckUrl}${d.identityCheckUrl.includes('?') ? '&' : '?'}return=${encodeURIComponent(`${page.url.origin}/applications/${sub.id}`)}`}>{t('applications.identityCheck.open')}</Button></div>
					</div>
				{/if}

				{#if confirmingDraft(d.id)}
					<p role="status">{t('pay.confirmingLong')}</p>
				{:else if d.status === 'PaymentRequired' && d.checkoutUrl}
					<div><Button href={d.checkoutUrl}>{t('applications.pay', { amount: d.quote ? f.money(d.quote.total, d.quote.currency) : '' })}</Button></div>
					<p class="text-xs text-muted-foreground">{t('apply.noRefund')}</p>
				{/if}

				{#if d.status === 'InformationRequested' && d.informationRequest}
					{@const ir = d.informationRequest}
					<form method="POST" action="?/respond" enctype="multipart/form-data" class="grid gap-3 rounded-lg border p-3" use:enhanceBusy={answering(d)}>
						<input type="hidden" name="id" value={d.id} />
						<input type="hidden" name="requestId" value={ir.id} />
						<div class="text-sm"><span class="font-medium">{t('applications.asks')}</span> {ir.question}</div>
						<div class="text-xs text-muted-foreground">{t('applications.respondBy', { when: f.dateTime(ir.respondBy) })}</div>
						{#each ir.documents ?? [] as doc, i (i)}
							<Label>
								<span>{doc.name}</span>
								<input type="file" name={`rfi-${i + 1}`} accept="application/pdf,image/jpeg,image/png" required={doc.required} class="text-sm file:me-3 file:rounded-md file:border file:bg-muted file:px-3 file:py-1.5" />
							</Label>
						{/each}
						{#if ir.documents?.length}<span class="text-xs text-muted-foreground">{t('applications.replyFiles')}</span>{/if}
						{#if ir.form}
							<ApplicantFormView layout={ir.form.layout} language={page.data.locale} defaultLanguage={ir.form.defaultLanguage} lookups={ir.form.lookups} namePrefix="form:" chooseLabel={t('apply.choose')} />
						{/if}
						<Label>{t('applications.answer')}<Textarea name="response" required={!ir.documents?.length && !ir.form} maxlength={4000} /></Label>
						<div><Button type="submit">{t('applications.sendAnswer')}</Button></div>
					</form>
				{/if}

				{#if d.informationAnswer}
					{@const answer = d.informationAnswer}
					<!-- ADR-092: to read back only; a new question of the country opens the form again. -->
					<div class="grid gap-2 rounded-lg border bg-muted/40 p-3 text-sm">
						<p><span class="font-medium">{t('applications.asks')}</span> {answer.question}</p>
						<div class="grid gap-1">
							<p class="font-medium">{t('applications.answered.title')}</p>
							{#if answer.response}<p class="whitespace-pre-line" dir="auto">{answer.response}</p>{/if}
							{#each answer.answers as a, i (i)}<p><span class="text-muted-foreground">{a.label}:</span> <bdi>{a.value}</bdi></p>{/each}
							{#if answer.files.length}<p><span class="text-muted-foreground">{t('applications.answered.files')}:</span> <bdi>{answer.files.join(', ')}</bdi></p>{/if}
						</div>
						<p class="text-xs text-muted-foreground">{t('applications.answered.sent', { when: f.dateTime(answer.sentAt) })}</p>
					</div>
				{/if}

				{#if d.status === 'Refused' && data.reconsideration[`${d.destination}:${d.productCode}`]}
					<details class="rounded-lg border p-3">
						<summary class="cursor-pointer text-sm font-medium">{t('applications.reconsider', { destination: country(d.destination), days: data.reconsideration[`${d.destination}:${d.productCode}`] ?? 0 })}</summary>
						<form method="POST" action="?/reconsider" class="mt-3 grid gap-3">
							<input type="hidden" name="id" value={d.id} />
							<Label>{t('applications.grounds')}<Textarea name="grounds" required maxlength={4000} /></Label>
							<div><Button type="submit" variant="outline">{t('applications.requestReconsideration')}</Button></div>
						</form>
					</details>
				{/if}

				{#if d.status === 'RequiresRelink'}
					<Alert title={t('applications.relink.title')}>{t('applications.relink.body')}</Alert>
					<form method="POST" action="?/relink"><input type="hidden" name="id" value={d.id} /><Button type="submit">{t('applications.relink.button')}</Button></form>
				{/if}

				{#if claims}
					<div class="rounded-lg border border-success/40 bg-success/5 p-3 text-sm">
						<div class="mb-1 font-medium">{t('applications.authorisation', { number: String(authz?.number ?? '') })}</div>
						<div>{t('applications.validUntil', { when: d.validUntil ? f.endDate(d.validUntil) : 'n/a' })}</div>
						<details class="mt-2">
							<summary class="cursor-pointer text-xs text-muted-foreground">{t('applications.credential')}</summary>
							<pre class="mt-2 overflow-x-auto text-xs" dir="ltr">{JSON.stringify(claims, null, 2)}</pre>
							<textarea readonly dir="ltr" aria-label={t('applications.credential')} class="mt-2 h-20 w-full rounded-lg border bg-card p-2 font-mono text-xs">{d.credentialJws}</textarea>
						</details>
						{#if d.walletOffer}
							<div class="mt-3 grid gap-2 border-t pt-3">
								<!-- ADR-089: one button. It has the code e-mailed, then opens the wallet, which asks for it. -->
								<form
									method="POST"
									action="?/walletCode"
									class="flex flex-wrap items-center gap-2"
									use:enhance={() => async ({ result, update }) => {
										const first = codeSent !== d.id;
										await update({ reset: false, invalidateAll: false });
										if (result.type === 'success' && first && d.walletOffer) location.href = d.walletOffer;
									}}>
									<input type="hidden" name="id" value={d.id} />
									{#if codeSent === d.id}
										<p role="status" class="w-full text-sm">{t('applications.wallet.codeSent')}</p>
										<a class={buttonClass('outline', 'sm')} href={d.walletOffer}>{t('applications.wallet.open')}</a>
										<Button type="submit" variant="ghost" size="sm">{t('applications.wallet.again')}</Button>
									{:else}
										<Button type="submit" variant="outline" size="sm">{t('applications.wallet.title')}</Button>
									{/if}
								</form>
								<details>
									<summary class="cursor-pointer text-xs text-muted-foreground">{t('applications.wallet.copy')}</summary>
									<textarea readonly dir="ltr" aria-label={t('applications.wallet.copy')} class="mt-2 h-16 w-full rounded-lg border bg-card p-2 font-mono text-xs">{d.walletOffer}</textarea>
								</details>
							</div>
						{/if}
					</div>
				{/if}

				{#if sub.subStatus !== 'Draft' && !terminal.has(d.status) && d.status !== 'Submitting'}
					<form method="POST" action="?/withdraw"><input type="hidden" name="id" value={d.id} /><Button type="submit" variant="ghost" size="sm">{t('applications.withdraw')}</Button></form>
				{/if}
			</div>
		</details>
	{/each}

	<!-- ADR-098 (Ahmad 31 December 2026): what comes next for the open application, also where it is read. -->
	{#if data.more || renewal}
		<div class="flex flex-wrap items-center gap-x-4 gap-y-2 px-1 text-sm">
			{#if data.more === 'add'}<Button href="/apply" variant="outline"><Plus />{t('applications.addCountry')}</Button>{:else if data.more}<p class="text-muted-foreground">{t('applications.allCountries')}</p>{/if}
			{#if renewal}<p class="text-muted-foreground">{t('applications.renewFrom', { when: f.endDate(renewal) })}</p>{/if}
		</div>
	{/if}
</div>
