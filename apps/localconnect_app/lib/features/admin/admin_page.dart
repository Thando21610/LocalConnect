import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:kite_ui/kite_ui.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/models.dart';
import '../../core/network/api_providers.dart';
import '../../core/widgets/common.dart';
import '../../core/widgets/form.dart';
import 'billing_admin.dart';
import 'business_admin.dart';
import 'enquiry_admin.dart';
import 'providers.dart';
import 'user_admin.dart';
import 'widgets.dart';

const _sections = [
  ('businesses', 'Businesses'),
  ('users', 'Users'),
  ('enquiries', 'Enquiries'),
  ('reports', 'Reports'),
  ('categories', 'Categories'),
  ('billing', 'Payments'),
  ('audit', 'Audit history'),
];

/// The section is part of the URL so that back and refresh keep it.
class AdminPage extends ConsumerWidget {
  const AdminPage({super.key, this.section});

  final String? section;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final current = _sections.any((s) => s.$1 == section) ? section! : 'businesses';
    return PageBody(
      title: 'Administration',
      actions: [IconButton(tooltip: 'Refresh', onPressed: () => reloadAdmin(ref), icon: const Icon(Icons.refresh))],
      children: [
        AsyncView(
          value: ref.watch(adminSummaryProvider),
          onRetry: () => reloadAdmin(ref),
          data: (s) => KiteStatGrid(
            height: 130,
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
        const SizedBox(height: 8),
        Choices<String>(_sections, selected: current, onSelected: (s) => context.go('/admin?section=$s')),
        const Divider(height: 20),
        switch (current) {
          'users' => const UsersSection(),
          'enquiries' => const EnquiriesSection(),
          'reports' => const _ReportsSection(),
          'categories' => const _CategoriesSection(),
          'billing' => const BillingSection(),
          'audit' => const _AuditSection(),
          _ => const BusinessesSection(),
        },
      ],
    );
  }
}

class _ReportsSection extends ConsumerWidget {
  const _ReportsSection();

  @override
  Widget build(BuildContext context, WidgetRef ref) => AsyncView(
    value: ref.watch(adminReportsProvider),
    onRetry: () => reloadAdmin(ref),
    data: (reports) => reports.isEmpty
        ? const EmptyState(icon: Icons.flag_outlined, title: 'No reports')
        : Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              for (final r in reports)
                Record(
                  r.businessName,
                  [r.reason, if (r.resolution != null) 'Outcome: ${r.resolution}'].join('\n'),
                  status: r.status,
                  actions: [
                    if (r.status == 'Open')
                      for (final (label, dismiss) in const [('Resolve', false), ('Dismiss', true)])
                        OutlinedButton(
                          onPressed: () => showFormDialog(
                            context,
                            title: '$label report',
                            submitLabel: 'Confirm',
                            fields: const [FieldSpec('resolution', 'What did you decide?', required: true, lines: 2)],
                            onSubmit: (v) async {
                              await ref.read(apiClientProvider).post('/admin/reports/${r.id}/resolve', {...v, 'dismiss': dismiss});
                              reloadAdmin(ref);
                            },
                          ),
                          child: Text(label),
                        ),
                  ],
                ),
            ],
          ),
  );
}

class _CategoriesSection extends ConsumerStatefulWidget {
  const _CategoriesSection();

  @override
  ConsumerState<_CategoriesSection> createState() => _CategoriesSectionState();
}

class _CategoriesSectionState extends ConsumerState<_CategoriesSection> {
  String _query = '';

  Future<void> _edit(Category? category) => showFormDialog(
    context,
    title: category == null ? 'Add category' : 'Edit category',
    submitLabel: 'Save category',
    success: 'Category saved',
    fields: [
      FieldSpec('name', 'Name', initial: category?.name ?? '', required: true),
      FieldSpec('isActive', 'Visibility', initial: '${category?.isActive ?? true}', choices: const {'true': 'Active', 'false': 'Hidden'}),
    ],
    onSubmit: (v) async {
      final body = {'name': v['name'], 'isActive': v['isActive'] == 'true'};
      final api = ref.read(apiClientProvider);
      await (category == null ? api.post('/admin/categories', body) : api.put('/admin/categories/${category.id}', body));
      reloadAdmin(ref);
    },
  );

  Future<void> _delete(Category category) async {
    if (!await confirmAction(context, title: 'Delete ${category.name}?', message: 'This cannot be undone.', confirm: 'Delete category')) {
      return;
    }
    if (!mounted) return;
    await attempt(context, () async {
      await ref.read(apiClientProvider).delete('/admin/categories/${category.id}');
      reloadAdmin(ref);
    }, success: 'Category deleted');
  }

  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.stretch,
    children: [
      Align(
        alignment: Alignment.centerLeft,
        child: FilledButton.icon(onPressed: () => _edit(null), icon: const Icon(Icons.add), label: const Text('Add category')),
      ),
      const SizedBox(height: 8),
      SearchField('Search categories, then press Enter', initial: _query, onSearch: (q) => setState(() => _query = q)),
      AsyncView(
        value: ref.watch(adminCategoriesProvider),
        onRetry: () => reloadAdmin(ref),
        data: (all) {
          final items = all.where((c) => c.name.toLowerCase().contains(_query.toLowerCase())).toList();
          if (items.isEmpty) {
            return const EmptyState(icon: Icons.category_outlined, title: 'No categories');
          }
          return Column(
            children: [
              for (final c in items)
                Card(
                  child: ListTile(
                    title: Text(c.name),
                    subtitle: Text('${c.isActive ? 'Active' : 'Hidden'} · ${c.businessCount ?? 0} businesses'),
                    onTap: () => _edit(c),
                    // A category in use can only be hidden.
                    trailing: c.businessCount == 0
                        ? IconButton(tooltip: 'Delete ${c.name}', icon: const Icon(Icons.delete_outline), onPressed: () => _delete(c))
                        : const Icon(Icons.edit_outlined),
                  ),
                ),
            ],
          );
        },
      ),
    ],
  );
}

class _AuditSection extends ConsumerStatefulWidget {
  const _AuditSection();

  @override
  ConsumerState<_AuditSection> createState() => _AuditSectionState();
}

class _AuditSectionState extends ConsumerState<_AuditSection> {
  int _page = 1;

  @override
  Widget build(BuildContext context) => AsyncView(
    value: ref.watch(adminAuditProvider(_page)),
    onRetry: () => reloadAdmin(ref),
    data: (entries) => Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        if (entries.isEmpty) const EmptyState(icon: Icons.history, title: 'No admin actions yet'),
        for (final a in entries)
          Card(
            child: ListTile(title: Text(a.action), subtitle: Text(['${a.actorEmail} · ${dateTime(a.createdAt)}', ?a.detail].join('\n'))),
          ),
        Pager(page: _page, hasMore: entries.length == 200, onPage: (p) => setState(() => _page = p)),
      ],
    ),
  );
}
