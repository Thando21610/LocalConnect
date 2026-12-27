import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:kite_ui/kite_ui.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/models.dart';
import '../../core/network/api_providers.dart';
import '../../core/widgets/common.dart';
import '../../core/widgets/form.dart';
import '../auth/session.dart';

FutureProvider<T> _admin<T>(Future<T> Function(Ref ref) load) => FutureProvider.autoDispose<T>((ref) {
      ref.watch(userIdProvider);
      return load(ref);
    });

final _summary = _admin((ref) => ref.watch(apiClientProvider).one('/admin/summary', AdminSummary.fromJson));
final _businesses = FutureProvider.autoDispose.family<Paged<Business>, ({String? status, int page})>((ref, filter) {
  ref.watch(userIdProvider);
  return ref.watch(apiClientProvider).one(
    '/admin/businesses',
    (j) => Paged.fromJson(j, Business.fromJson),
    query: {'status': ?filter.status, 'page': filter.page},
  );
});
final _users = FutureProvider.autoDispose.family<Paged<User>, ({String q, int page})>((ref, filter) {
  ref.watch(userIdProvider);
  return ref.watch(apiClientProvider).one('/admin/users', (j) => Paged.fromJson(j, User.fromJson), query: {'q': filter.q, 'page': filter.page});
});
final _reports = _admin((ref) => ref.watch(apiClientProvider).many('/admin/reports', Report.fromJson));
final _categories = _admin((ref) => ref.watch(apiClientProvider).many('/admin/categories', Category.fromJson));
final _audit = _admin((ref) => ref.watch(apiClientProvider).many('/admin/audit', AuditEntry.fromJson));

enum _Section { businesses, users, reports, categories, audit }

class AdminPage extends ConsumerStatefulWidget {
  const AdminPage({super.key});

  @override
  ConsumerState<AdminPage> createState() => _AdminPageState();
}

class _AdminPageState extends ConsumerState<AdminPage> {
  _Section _section = _Section.businesses;
  String? _status = 'Pending';
  int _page = 1;
  String _userQuery = '';

  void _reload() {
    ref.invalidate(_summary);
    ref.invalidate(_businesses);
    ref.invalidate(_users);
    ref.invalidate(_reports);
    ref.invalidate(_categories);
    ref.invalidate(categoriesProvider);
    ref.invalidate(_audit);
  }

  Future<void> _send(String path, Map<String, dynamic> body) async {
    await ref.read(apiClientProvider).post(path, body);
    _reload();
  }

  /// Approvals go straight through; rejecting or suspending needs a recorded reason.
  Widget _action(String label, String path, {bool needsReason = false}) {
    if (!needsReason) {
      return BusyButton(label: label, tonal: true, onPressed: () => attempt(context, () => _send(path, {}), success: '$label: done'));
    }
    return OutlinedButton(
      onPressed: () => showFormDialog(
        context,
        title: label,
        submitLabel: 'Confirm',
        success: '$label: done',
        fields: const [FieldSpec('reason', 'Reason', required: true, lines: 2)],
        onSubmit: (v) => _send(path, v),
      ),
      child: Text(label),
    );
  }

  Widget _pager(Paged<Object> page) => page.page == 1 && !page.hasMore
      ? const SizedBox.shrink()
      : Row(
          mainAxisAlignment: MainAxisAlignment.center,
          children: [
            TextButton(onPressed: page.page > 1 ? () => setState(() => _page--) : null, child: const Text('Previous')),
            Text('Page ${page.page}'),
            TextButton(onPressed: page.hasMore ? () => setState(() => _page++) : null, child: const Text('Next')),
          ],
        );

  Widget _record(String title, String subtitle, String? status, List<Widget> actions) => Padding(
        padding: const EdgeInsets.symmetric(vertical: 6),
        child: KiteCard(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Row(
                children: [
                  Expanded(child: Text(title, style: const TextStyle(fontWeight: FontWeight.w700))),
                  if (status != null) StatusBadge(status),
                ],
              ),
              Text(subtitle),
              if (actions.isNotEmpty) ...[const SizedBox(height: 8), Wrap(spacing: 8, runSpacing: 8, children: actions)],
            ],
          ),
        ),
      );

  Widget _list<T>(AsyncValue<List<T>> value, String empty, Widget Function(T) row) => AsyncView(
        value: value,
        onRetry: _reload,
        data: (items) => items.isEmpty
            ? EmptyState(icon: Icons.inbox_outlined, title: empty)
            : Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [for (final i in items) row(i)]),
      );

  Widget _businessSection() {
    final filter = (status: _status, page: _page);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Wrap(
          spacing: 8,
          children: [
            for (final s in const [null, 'Pending', 'Verified', 'Rejected', 'Suspended'])
              ChoiceChip(
                label: Text(s ?? 'All'),
                selected: _status == s,
                onSelected: (_) => setState(() {
                  _status = s;
                  _page = 1;
                }),
              ),
          ],
        ),
        AsyncView(
          value: ref.watch(_businesses(filter)),
          onRetry: _reload,
          data: (page) => Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              if (page.items.isEmpty) const EmptyState(icon: Icons.verified_outlined, title: 'No businesses in this list'),
              for (final b in page.items)
                _record(
                  b.name,
                  [
                    '${b.category} · ${b.city}',
                    b.description,
                    [b.address, b.phone, b.email, b.website].whereType<String>().join(' · '),
                    if (b.statusReason != null) 'Reason: ${b.statusReason}',
                  ].where((s) => s.isNotEmpty).join('\n'),
                  b.status,
                  [
                    if (b.status == 'Pending' || b.status == 'Rejected') _action('Verify', '/admin/businesses/${b.id}/verify'),
                    if (b.status == 'Pending') _action('Reject', '/admin/businesses/${b.id}/reject', needsReason: true),
                    if (b.status == 'Pending' || b.status == 'Verified')
                      _action('Suspend', '/admin/businesses/${b.id}/suspend', needsReason: true),
                    if (b.status == 'Suspended') _action('Reactivate', '/admin/businesses/${b.id}/reactivate'),
                  ],
                ),
              _pager(page),
            ],
          ),
        ),
      ],
    );
  }

  Widget _userSection() => Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          TextField(
            decoration: const InputDecoration(labelText: 'Search by name or email, then press Enter'),
            onSubmitted: (v) => setState(() {
              _userQuery = v.trim();
              _page = 1;
            }),
          ),
          AsyncView(
            value: ref.watch(_users((q: _userQuery, page: _page))),
            onRetry: _reload,
            data: (page) => Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                if (page.items.isEmpty) const EmptyState(icon: Icons.person_search, title: 'No users found'),
                for (final u in page.items)
                  _record('${u.displayName} (${u.email})', u.role.wire, u.isSuspended ? 'Suspended' : null, [
                    if (u.role != Role.admin)
                      u.isSuspended
                          ? _action('Reactivate user', '/admin/users/${u.id}/reactivate')
                          : _action('Suspend user', '/admin/users/${u.id}/suspend', needsReason: true),
                  ]),
                _pager(page),
              ],
            ),
          ),
        ],
      );

  Widget _reportSection() => _list<Report>(
        ref.watch(_reports),
        'No reports',
        (r) => _record(r.businessName, [r.reason, if (r.resolution != null) 'Outcome: ${r.resolution}'].join('\n'), r.status, [
          if (r.status == 'Open')
            for (final (label, dismiss) in const [('Resolve', false), ('Dismiss', true)])
              OutlinedButton(
                onPressed: () => showFormDialog(
                  context,
                  title: '$label report',
                  submitLabel: 'Confirm',
                  fields: const [FieldSpec('resolution', 'What did you decide?', required: true, lines: 2)],
                  onSubmit: (v) => _send('/admin/reports/${r.id}/resolve', {...v, 'dismiss': dismiss}),
                ),
                child: Text(label),
              ),
        ]),
      );

  Future<void> _editCategory(Category? category) => showFormDialog(
        context,
        title: category == null ? 'Add category' : 'Edit category',
        submitLabel: 'Save category',
        fields: [
          FieldSpec('name', 'Name', initial: category?.name ?? '', required: true),
          FieldSpec('isActive', 'Visibility', initial: '${category?.isActive ?? true}', choices: const {'true': 'Active', 'false': 'Hidden'}),
        ],
        onSubmit: (v) async {
          final body = {'name': v['name'], 'isActive': v['isActive'] == 'true'};
          final api = ref.read(apiClientProvider);
          await (category == null ? api.post('/admin/categories', body) : api.put('/admin/categories/${category.id}', body));
          _reload();
        },
      );

  Widget _categorySection() => Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Align(
            alignment: Alignment.centerLeft,
            child: FilledButton.icon(onPressed: () => _editCategory(null), icon: const Icon(Icons.add), label: const Text('Add category')),
          ),
          _list<Category>(
            ref.watch(_categories),
            'No categories',
            (c) => Card(
              child: ListTile(
                title: Text(c.name),
                subtitle: Text(c.isActive ? 'Active' : 'Hidden'),
                trailing: const Icon(Icons.edit_outlined),
                onTap: () => _editCategory(c),
              ),
            ),
          ),
        ],
      );

  @override
  Widget build(BuildContext context) {
    return PageBody(
      title: 'Administration',
      actions: [IconButton(tooltip: 'Refresh', onPressed: _reload, icon: const Icon(Icons.refresh))],
      children: [
        AsyncView(
          value: ref.watch(_summary),
          onRetry: _reload,
          data: (s) => KiteStatGrid(
            height: 110,
            minTileWidth: 150,
            children: [
              KiteStat(label: 'Users', value: '${s.users}'),
              KiteStat(label: 'Pending', value: '${s.pending}'),
              KiteStat(label: 'Verified', value: '${s.verified}'),
              KiteStat(label: 'Suspended', value: '${s.suspended}'),
              KiteStat(label: 'Enquiries', value: '${s.enquiries}'),
              KiteStat(label: 'Quotations', value: '${s.quotes}'),
              KiteStat(label: 'Open reports', value: '${s.openReports}'),
            ],
          ),
        ),
        const SizedBox(height: 16),
        Wrap(
          spacing: 8,
          runSpacing: 8,
          children: [
            for (final (section, label) in const [
              (_Section.businesses, 'Businesses'),
              (_Section.users, 'Users'),
              (_Section.reports, 'Reports'),
              (_Section.categories, 'Categories'),
              (_Section.audit, 'Audit history'),
            ])
              ChoiceChip(
                label: Text(label),
                selected: _section == section,
                onSelected: (_) => setState(() {
                  _section = section;
                  _page = 1;
                }),
              ),
          ],
        ),
        const Divider(height: 28),
        switch (_section) {
          _Section.businesses => _businessSection(),
          _Section.users => _userSection(),
          _Section.reports => _reportSection(),
          _Section.categories => _categorySection(),
          _Section.audit => _list<AuditEntry>(
              ref.watch(_audit),
              'No moderation actions yet',
              (a) => Card(
                child: ListTile(
                  title: Text(a.action),
                  subtitle: Text(['${a.actorEmail} · ${dateTime(a.createdAt)}', ?a.detail].join('\n')),
                ),
              ),
            ),
        },
      ],
    );
  }
}
