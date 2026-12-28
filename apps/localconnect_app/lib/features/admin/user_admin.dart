import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/models.dart';
import '../../core/network/api_providers.dart';
import '../../core/widgets/common.dart';
import '../../core/widgets/form.dart';
import '../auth/session.dart';
import 'providers.dart';
import 'widgets.dart';

const roleLabels = {'Customer': 'Customer', 'BusinessOwner': 'Business owner', 'Admin': 'Administrator'};

String? userStatus(User u) => u.isDeleted ? 'Deleted' : (u.isSuspended ? 'Suspended' : null);

Future<void> _editUser(BuildContext context, WidgetRef ref, User? user) {
  final self = user != null && user.id == ref.read(sessionProvider).user?.id;
  return showFormDialog(
    context,
    title: user == null ? 'Add user' : 'Edit user',
    submitLabel: 'Save user',
    success: 'User saved',
    fields: [
      FieldSpec('displayName', 'Name', initial: user?.displayName ?? '', required: true),
      FieldSpec('email', 'Email', initial: user?.email ?? '', required: true, keyboard: TextInputType.emailAddress),
      FieldSpec('phone', 'Phone (optional)', initial: user?.phone ?? '', keyboard: TextInputType.phone),
      // Administrators cannot change their own role; the API refuses it too.
      if (!self) FieldSpec('role', 'Role', initial: user?.role.wire ?? 'Customer', required: true, choices: roleLabels),
      if (user == null)
        const FieldSpec(
          'password',
          'Temporary password',
          required: true,
          obscure: true,
          hint: 'At least 10 characters, with a letter and a number',
        )
      else if (!self)
        const FieldSpec('newPassword', 'New password (blank keeps the current one)', obscure: true),
    ],
    onSubmit: (v) async {
      final body = {...v, if (self) 'role': user.role.wire};
      final api = ref.read(apiClientProvider);
      await (user == null ? api.post('/admin/users', body) : api.put('/admin/users/${user.id}', body));
      reloadAdmin(ref);
    },
  );
}

class UsersSection extends ConsumerStatefulWidget {
  const UsersSection({super.key});

  @override
  ConsumerState<UsersSection> createState() => _UsersSectionState();
}

class _UsersSectionState extends ConsumerState<UsersSection> {
  UserFilter _filter = (q: '', role: null, state: null, page: 1);

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Align(
          alignment: Alignment.centerLeft,
          child: FilledButton.icon(
            onPressed: () => _editUser(context, ref, null),
            icon: const Icon(Icons.person_add_alt),
            label: const Text('Add user'),
          ),
        ),
        const SizedBox(height: 8),
        SearchField(
          'Search by name or email, then press Enter',
          initial: _filter.q,
          onSearch: (q) => setState(() => _filter = (q: q, role: _filter.role, state: _filter.state, page: 1)),
        ),
        Choices<String?>(
          const [(null, 'All roles'), ('Customer', 'Customers'), ('BusinessOwner', 'Owners'), ('Admin', 'Administrators')],
          selected: _filter.role,
          onSelected: (role) => setState(() => _filter = (q: _filter.q, role: role, state: _filter.state, page: 1)),
        ),
        Choices<String?>(
          const [(null, 'Current'), ('active', 'Active'), ('suspended', 'Suspended'), ('deleted', 'Deleted')],
          selected: _filter.state,
          onSelected: (state) => setState(() => _filter = (q: _filter.q, role: _filter.role, state: state, page: 1)),
        ),
        AsyncView(
          value: ref.watch(adminUsersProvider(_filter)),
          onRetry: () => reloadAdmin(ref),
          data: (page) => Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              if (page.items.isEmpty) const EmptyState(icon: Icons.person_search, title: 'No users found'),
              for (final u in page.items)
                Card(
                  child: ListTile(
                    title: Text(u.displayName),
                    subtitle: Text('${u.email} · ${roleLabels[u.role.wire]}'),
                    trailing: userStatus(u) == null ? const Icon(Icons.chevron_right) : StatusBadge(userStatus(u)!),
                    onTap: () => context.go('/admin/users/${u.id}'),
                  ),
                ),
              Pager(
                page: page.page,
                hasMore: page.hasMore,
                onPage: (p) => setState(() => _filter = (q: _filter.q, role: _filter.role, state: _filter.state, page: p)),
              ),
            ],
          ),
        ),
      ],
    );
  }
}

class AdminUserPage extends ConsumerWidget {
  const AdminUserPage({super.key, required this.id});

  final String id;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final me = ref.watch(sessionProvider).user?.id;
    return PageBody(
      title: 'User',
      actions: [TextButton(onPressed: () => context.go('/admin?section=users'), child: const Text('All users'))],
      children: [
        AsyncView(
          value: ref.watch(adminUserProvider(id)),
          onRetry: () => ref.invalidate(adminUserProvider(id)),
          data: (detail) {
            final u = detail.user;
            final self = u.id == me;
            return Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Record(
                  u.displayName,
                  [
                    u.email,
                    ?u.phone,
                    roleLabels[u.role.wire]!,
                    'Enquiries: ${detail.enquiries} · Quotations: ${detail.quotes}',
                    if (self) 'This is your own account. It cannot be suspended, deleted or given another role.',
                  ].join('\n'),
                  status: userStatus(u),
                  actions: [
                    if (!u.isDeleted)
                      FilledButton.icon(
                        onPressed: () => _editUser(context, ref, u),
                        icon: const Icon(Icons.edit_outlined, size: 18),
                        label: const Text('Edit user'),
                      ),
                    if (!self && !u.isSuspended) reasonAction(context, ref, 'Suspend user', '/admin/users/$id/suspend'),
                    if (u.isSuspended)
                      adminAction(context, ref, u.isDeleted ? 'Restore user' : 'Reactivate user', '/admin/users/$id/reactivate'),
                    if (!self && !u.isDeleted)
                      reasonAction(
                        context,
                        ref,
                        'Delete user',
                        '/admin/users/$id/delete',
                        title: 'Delete ${u.displayName}? Their sign-in stops and any listing is archived. History is kept.',
                      ),
                  ],
                ),
                if (detail.businessId != null)
                  Card(
                    child: ListTile(
                      leading: const Icon(Icons.storefront_outlined),
                      title: Text(detail.businessName!),
                      subtitle: const Text('Business listing'),
                      trailing: const Icon(Icons.chevron_right),
                      onTap: () => context.go('/admin/businesses/${detail.businessId}'),
                    ),
                  ),
              ],
            );
          },
        ),
      ],
    );
  }
}
