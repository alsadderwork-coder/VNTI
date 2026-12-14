<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { when } from '#lib/index.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const roles = [
		['officer', 'Officer'],
		['supervisor', 'Supervisor'],
		['country-admin', 'Country administrator']
	];
</script>

<div class="grid gap-4">
	<div>
		<h1 class="text-2xl font-semibold">Staff</h1>
		<p class="text-sm text-muted-foreground">
			Officer accounts of this country only. Administrators manage accounts and configuration and cannot open cases. Every change is audited with its reason.
		</p>
	</div>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}

	<Card>
		<CardHeader>
			<CardTitle>Invite</CardTitle>
			<CardDescription>The person receives a code by e-mail and chooses their own password.</CardDescription>
		</CardHeader>
		<CardContent>
			<form method="POST" action="?/invite" class="flex flex-wrap items-end gap-3">
				<Label>Email<Input name="email" type="email" required class="w-64" /></Label>
				<Label>Name<Input name="displayName" required maxlength={100} class="w-48" /></Label>
				<Label>Role<Select name="role" class="w-48">{#each roles as [value, text] (value)}<option {value}>{text}</option>{/each}</Select></Label>
				<Button type="submit">Send invitation</Button>
			</form>
		</CardContent>
	</Card>

	<Card>
		<CardContent class="pt-5">
			<table class="w-full text-sm">
				<thead class="text-start text-muted-foreground">
					<tr><th class="py-1">Account</th><th>Role</th><th>State</th><th>Change</th></tr>
				</thead>
				<tbody>
					{#each data.users as u (u.id)}
						<tr class="border-t align-top">
							<td class="py-2">{u.displayName}<div class="text-xs text-muted-foreground">{u.email}, since {when(u.createdAt)}</div></td>
							<td>{roles.find(([v]) => v === u.role)?.[1] ?? u.role}</td>
							<td class="flex flex-wrap gap-1 py-2">
								<Badge variant={u.active ? 'secondary' : 'outline'}>{u.active ? 'Active' : 'Deactivated'}</Badge>
								{#if u.invitationPending}<Badge variant="outline">Invitation pending</Badge>{/if}
								{#if u.locked}<Badge variant="destructive">Locked</Badge>{/if}
							</td>
							<td>
								{#if u.id === data.self}
									<span class="text-xs text-muted-foreground">Your own account is changed by another administrator.</span>
								{:else}
									<div class="grid gap-2">
										<form method="POST" action="?/role" class="flex flex-wrap gap-2">
											<input type="hidden" name="id" value={u.id} /><input type="hidden" name="email" value={u.email} />
											<Select name="role" class="w-44" value={u.role}>{#each roles as [value, text] (value)}<option {value}>{text}</option>{/each}</Select>
											<Input name="reason" required placeholder="Reason" class="w-40" />
											<Button type="submit" size="sm" variant="outline">Change role</Button>
										</form>
										<form method="POST" action="?/active" class="flex flex-wrap gap-2">
											<input type="hidden" name="id" value={u.id} /><input type="hidden" name="email" value={u.email} />
											<input type="hidden" name="active" value={String(!u.active)} />
											<Input name="reason" required placeholder="Reason" class="w-40" />
											<Button type="submit" size="sm" variant={u.active ? 'destructive' : 'outline'}>{u.active ? 'Deactivate' : 'Reactivate'}</Button>
										</form>
										<div class="flex gap-2">
											{#if u.locked}
												<form method="POST" action="?/unlock"><input type="hidden" name="id" value={u.id} /><input type="hidden" name="email" value={u.email} /><Button type="submit" size="sm" variant="outline">Unlock</Button></form>
											{/if}
											{#if u.invitationPending}
												<form method="POST" action="?/reinvite"><input type="hidden" name="id" value={u.id} /><input type="hidden" name="email" value={u.email} /><Button type="submit" size="sm" variant="outline">Send a new code</Button></form>
											{/if}
										</div>
									</div>
								{/if}
							</td>
						</tr>
					{/each}
				</tbody>
			</table>
		</CardContent>
	</Card>
</div>
