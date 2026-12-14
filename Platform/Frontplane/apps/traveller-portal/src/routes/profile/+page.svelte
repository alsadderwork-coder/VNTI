<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Select from '@vnti/ui/select.svelte';
	import { statusLabel, statusVariant } from '#lib/index.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const profile = $derived(data.profile);
	const activeDocument = $derived(profile.documents.find((d) => d.status === 'Active' && d.documentType === 'P'));
	const typeLabel = (code: string) => data.documentTypes.find((t) => t.code === code)?.label ?? code;
	const scripts = [
		['Arab', 'Arabic'],
		['Latn', 'Latin'],
		['Cyrl', 'Cyrillic'],
		['Grek', 'Greek'],
		['Hebr', 'Hebrew'],
		['Deva', 'Devanagari'],
		['Thai', 'Thai'],
		['Hani', 'Chinese (Han)']
	];
</script>

<div class="grid gap-6">
	<div class="flex items-center justify-between">
		<div>
			<h1 class="text-2xl font-semibold">Your profile</h1>
			<p class="text-sm text-muted-foreground">Reusable across destinations. Each destination receives only what its product needs, with your consent.</p>
		</div>
		<Badge variant={statusVariant(profile.status) as never}>{statusLabel(profile.status)}</Badge>
	</div>

	{#if profile.status === 'DuplicateReview'}
		<Alert title="Under review">Your identity matched another profile. A platform reviewer is checking it; you can apply once it is resolved.</Alert>
	{/if}

	<Card>
		<CardHeader>
			<CardTitle>1. Personal details</CardTitle>
			<CardDescription>As printed in your passport.</CardDescription>
		</CardHeader>
		<CardContent>
			<form method="POST" action="?/personal" class="grid gap-4 sm:grid-cols-2">
				{#if form?.section === 'personal' && form.error}<Alert variant="destructive" class="sm:col-span-2">{form.error}</Alert>{/if}
				{#if form?.section === 'personal' && form.saved}<Alert class="sm:col-span-2">Saved.</Alert>{/if}
				<Label>Given names<Input name="givenNames" required value={profile.personal?.givenNames ?? ''} /></Label>
				<Label>Surname<Input name="surname" required value={profile.personal?.surname ?? ''} /></Label>
				<Label>Date of birth<Input name="dateOfBirth" type="date" required value={profile.personal?.dateOfBirth ?? ''} /></Label>
				<Label>Nationality (3-letter code, e.g. JOR)<Input name="nationality" required maxlength={3} minlength={3} value={profile.personal?.nationality ?? ''} /></Label>
				<div class="sm:col-span-2"><Button type="submit">Save details</Button></div>
			</form>
		</CardContent>
	</Card>

	<Card>
		<CardHeader>
			<CardTitle>2. Passport and other documents</CardTitle>
			<CardDescription>
				Your passport is your travel document. A new passport replaces the active one, and authorisations bound to the old passport then ask you to re-link. You may also add a national identity card or residence permit; a destination receives one only if its product asks for it.
			</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			{#if profile.documents.length}
				<table class="w-full text-sm">
					<thead class="text-left text-muted-foreground">
						<tr><th class="py-1">Type</th><th>Number</th><th>Issuer</th><th>Expires</th><th>Chip</th><th>Status</th></tr>
					</thead>
					<tbody>
						{#each profile.documents as doc (doc.id)}
							<tr class="border-t">
								<td class="py-2">{typeLabel(doc.documentType)}</td>
								<td class="font-mono">{doc.numberMasked}</td>
								<td>{doc.issuingCountry}</td>
								<td>{doc.expiresOn}</td>
								<td>{statusLabel(doc.chipStatus)}</td>
								<td><Badge variant={statusVariant(doc.status) as never}>{doc.status}</Badge></td>
							</tr>
						{/each}
					</tbody>
				</table>
			{/if}
			<form method="POST" action="?/document" class="grid gap-4 sm:grid-cols-4">
				{#if form?.section === 'document' && form.error}<Alert variant="destructive" class="sm:col-span-4">{form.error}</Alert>{/if}
				<Label>Document type<Select name="documentType">{#each data.documentTypes as t (t.code)}<option value={t.code}>{t.label}</option>{/each}</Select></Label>
				<Label>Issuing state (3-letter code)<Input name="issuingCountry" required maxlength={3} minlength={3} /></Label>
				<Label>Document number<Input name="number" required /></Label>
				<Label>Expiry date<Input name="expiresOn" type="date" required /></Label>
				<div class="sm:col-span-4">
					<Button type="submit" variant={activeDocument ? 'outline' : 'default'}>Add or replace document</Button>
				</div>
			</form>
			<p class="text-xs text-muted-foreground">Pilot test numbers: a prefix of FAKE fails authenticity, NOCHIP has no chip, BADCHIP fails chip verification, LOST is reported lost or stolen.</p>
		</CardContent>
	</Card>

	<Card>
		<CardHeader>
			<CardTitle>Names in other scripts (optional)</CardTitle>
			<CardDescription>
				Your name as written in another script, another name you are known by, or a former name. These are your own declarations, not verified, and a destination receives them only if its product asks for that script.
			</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			{#if form?.section === 'names' && form.error}<Alert variant="destructive">{form.error}</Alert>{/if}
			{#if profile.names.length}
				<table class="w-full text-sm">
					<thead class="text-left text-muted-foreground"><tr><th class="py-1">Name</th><th>Script</th><th>Kind</th><th>Scheme</th><th></th></tr></thead>
					<tbody>
						{#each profile.names as n (n.id)}
							<tr class="border-t">
								<td class="py-2" dir="auto">{n.givenNames} {n.surname}</td>
								<td>{scripts.find(([c]) => c === n.script)?.[1] ?? n.script}</td>
								<td>{n.purpose}</td>
								<td>{n.transliterationScheme ?? ''}</td>
								<td><form method="POST" action="?/nameRemove"><input type="hidden" name="id" value={n.id} /><Button type="submit" size="sm" variant="ghost">Remove</Button></form></td>
							</tr>
						{/each}
					</tbody>
				</table>
			{/if}
			<form method="POST" action="?/nameAdd" class="grid gap-4 sm:grid-cols-3">
				<Label>Script<Select name="script">{#each scripts as [code, name] (code)}<option value={code}>{name}</option>{/each}</Select></Label>
				<Label>Kind<Select name="purpose"><option value="native">Name in my own script</option><option value="alias">Other name</option><option value="previous">Former name</option></Select></Label>
				<Label>Transliteration scheme (optional)<Input name="transliterationScheme" maxlength={60} placeholder="e.g. ICAO Doc 9303" /></Label>
				<Label>Given names<Input name="givenNames" required dir="auto" /></Label>
				<Label>Surname<Input name="surname" required dir="auto" /></Label>
				<div class="flex items-end"><Button type="submit" variant="outline">Add name</Button></div>
			</form>
		</CardContent>
	</Card>

	<Card>
		<CardHeader>
			<CardTitle>3. Identity verification</CardTitle>
			<CardDescription>In production this runs in the mobile app with the provider SDK (liveness and face match). The pilot simulates it with a face token.</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			<form method="POST" action="?/identity" class="flex flex-wrap items-end gap-3">
				{#if form?.section === 'identity' && form.error}<Alert variant="destructive" class="w-full">{form.error}</Alert>{/if}
				<Label class="min-w-64 flex-1">Face token<Input name="faceToken" required placeholder="any text; same token on two profiles = duplicate" /></Label>
				<Button type="submit" disabled={!activeDocument}>Verify identity</Button>
			</form>
			<p class="text-xs text-muted-foreground">Tokens containing spoof, lowmatch or nomatch simulate a failed liveness check, a low-confidence match and no match.</p>
			{#if profile.evidence.length}
				<table class="w-full text-sm">
					<thead class="text-left text-muted-foreground">
						<tr><th class="py-1">Evidence</th><th>Outcome</th><th>Confidence</th><th>Provider</th><th>When</th></tr>
					</thead>
					<tbody>
						{#each profile.evidence as e (e.id)}
							<tr class="border-t">
								<td class="py-2">{statusLabel(e.kind)}</td>
								<td><Badge variant={e.outcome === 'Passed' ? 'success' : e.outcome === 'Failed' ? 'destructive' : 'warning'}>{e.outcome}</Badge></td>
								<td>{e.confidence ?? 'n/a'}</td>
								<td>{e.provider}</td>
								<td>{new Date(e.observedAt).toLocaleString()}</td>
							</tr>
						{/each}
					</tbody>
				</table>
			{/if}
		</CardContent>
	</Card>

	<Card>
		<CardHeader>
			<CardTitle>4. Financial evidence (optional)</CardTitle>
			<CardDescription>Some destinations ask for proof of funds. The document stays in your vault; a destination receives only the figures its product is allowed to see, and only when you apply.</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			{#if form?.section === 'financial' && form.error}<Alert variant="destructive">{form.error}</Alert>{/if}
			<form method="POST" action="?/openBanking" class="flex flex-wrap items-end gap-3">
				<Label class="min-w-64 flex-1">Connect your bank (preferred: the bank confirms the figures)
					<Select name="bankId">
						<option value="synthetic-bank-a">Synthetic Bank A</option>
						<option value="synthetic-bank-b">Synthetic Bank B</option>
					</Select>
				</Label>
				<Button type="submit" variant="outline">Connect bank</Button>
			</form>
			<form method="POST" action="?/financialUpload" enctype="multipart/form-data" class="flex flex-wrap items-end gap-3">
				<Label class="min-w-64 flex-1">Or upload a bank statement, payslip or salary certificate (PDF, JPEG or PNG, up to 5 MB)
					<Input type="file" name="file" accept="application/pdf,image/jpeg,image/png" required />
				</Label>
				<Button type="submit">Upload</Button>
			</form>
			{#if data.financial.length}
				<table class="w-full text-sm">
					<thead class="text-left text-muted-foreground">
						<tr><th class="py-1">Source</th><th>Type</th><th>Average balance</th><th>Checks</th><th></th></tr>
					</thead>
					<tbody>
						{#each data.financial as f (f.id)}
							<tr class="border-t align-top">
								<td class="py-2">{f.method === 'open-banking' ? 'Bank connection' : f.fileName}</td>
								<td>{statusLabel(f.documentClass ?? 'Unknown')}</td>
								<td>{f.assertions?.averageBalance ?? 'n/a'} {f.assertions?.currency ?? ''}</td>
								<td>
									{#if f.issues.length === 0}<Badge variant="success">No issues</Badge>{:else}
										{#each f.issues as i (i.code + i.detail)}<div class="text-xs">{i.detail}</div>{/each}
									{/if}
								</td>
								<td>
									<form method="POST" action="?/financialDelete"><input type="hidden" name="id" value={f.id} /><Button type="submit" variant="ghost" size="sm">Delete</Button></form>
								</td>
							</tr>
						{/each}
					</tbody>
				</table>
			{/if}
		</CardContent>
	</Card>
</div>
