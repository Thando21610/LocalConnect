import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/location.dart';
import '../../core/models.dart';
import '../../core/network/api_client.dart';
import '../../core/network/api_providers.dart';
import '../../core/widgets/common.dart';
import '../../core/widgets/form.dart';
import '../business/forms.dart';
import 'providers.dart';
import 'widgets.dart';

/// Resolves the email an administrator typed to an owner account.
Future<String> _ownerId(WidgetRef ref, String email) async {
  final wanted = email.trim().toLowerCase();
  final page = await ref
      .read(apiClientProvider)
      .one(
        '/admin/users',
        (j) => Paged.fromJson(j, User.fromJson),
        query: {'q': wanted, 'role': 'BusinessOwner', 'state': 'active', 'pageSize': 100},
      );
  return page.items.where((u) => u.email.toLowerCase() == wanted).firstOrNull?.id ??
      (throw const ApiException('No active business owner has that email address.'));
}

/// Moderation actions valid for the listing's current state.
List<Widget> _moderation(BuildContext context, WidgetRef ref, Business b) {
  final base = '/admin/businesses/${b.id}';
  if (b.isArchived) {
    return [adminAction(context, ref, 'Restore', '$base/restore')];
  }
  return [
    if (b.status == 'Pending' || b.status == 'Rejected') adminAction(context, ref, 'Verify', '$base/verify'),
    if (b.status == 'Pending') reasonAction(context, ref, 'Reject', '$base/reject'),
    if (b.status == 'Pending' || b.status == 'Verified') reasonAction(context, ref, 'Suspend', '$base/suspend'),
    if (b.status == 'Suspended') adminAction(context, ref, 'Reactivate', '$base/reactivate'),
  ];
}

class BusinessesSection extends ConsumerStatefulWidget {
  const BusinessesSection({super.key});

  @override
  ConsumerState<BusinessesSection> createState() => _BusinessesSectionState();
}

class _BusinessesSectionState extends ConsumerState<BusinessesSection> {
  BusinessFilter _filter = (status: 'Pending', archived: false, q: '', categoryId: null, page: 1);

  void _set({required String? status, required bool archived, String? q, int page = 1}) =>
      setState(() => _filter = (status: status, archived: archived, q: q ?? _filter.q, categoryId: _filter.categoryId, page: page));

  Future<void> _create() async {
    final List<Category> categories;
    try {
      categories = await ref.read(categoriesProvider.future);
    } catch (error) {
      if (mounted) showMessage(context, errorText(error));
      return;
    }
    if (!mounted) return;
    String? created;
    final done = await showFormDialog(
      context,
      title: 'Add business',
      submitLabel: 'Create business',
      success: 'Business created',
      fields: [
        const FieldSpec('ownerEmail', 'Owner email (an existing business owner)', required: true, keyboard: TextInputType.emailAddress),
        ...businessFields(categories, null),
        const FieldSpec('verify', 'Publish', initial: 'false', required: true, choices: {'false': 'Keep pending', 'true': 'Verify now'}),
      ],
      fills: [businessLocationFill(ref.read(locationServiceProvider))],
      onSubmit: (v) async {
        final profile = businessBody(
          {...v}
            ..remove('ownerEmail')
            ..remove('verify'),
        );
        final data = await ref.read(apiClientProvider).post('/admin/businesses', {
          'ownerId': await _ownerId(ref, v['ownerEmail']!),
          'profile': profile,
          'verify': v['verify'] == 'true',
        });
        created = AdminBusinessDetail.fromJson(data as Json).business.id;
        reloadAdmin(ref);
      },
    );
    if (done && mounted) context.go('/admin/businesses/$created');
  }

  @override
  Widget build(BuildContext context) {
    final filter = _filter;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Align(
          alignment: Alignment.centerLeft,
          child: FilledButton.icon(onPressed: _create, icon: const Icon(Icons.add_business_outlined), label: const Text('Add business')),
        ),
        const SizedBox(height: 8),
        SearchField(
          'Search by business name or town, then press Enter',
          initial: filter.q,
          onSearch: (q) => _set(status: filter.status, archived: filter.archived, q: q),
        ),
        Choices<String>(
          const [
            ('All', 'All'),
            ('Pending', 'Pending'),
            ('Verified', 'Verified'),
            ('Rejected', 'Rejected'),
            ('Suspended', 'Suspended'),
            ('Archived', 'Archived'),
          ],
          selected: filter.archived ? 'Archived' : filter.status ?? 'All',
          onSelected: (v) => _set(status: v == 'All' || v == 'Archived' ? null : v, archived: v == 'Archived'),
        ),
        AsyncView(
          value: ref.watch(adminBusinessesProvider(filter)),
          onRetry: () => reloadAdmin(ref),
          data: (page) => Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              if (page.items.isEmpty) const EmptyState(icon: Icons.verified_outlined, title: 'No businesses in this list'),
              for (final b in page.items)
                Record(
                  b.name,
                  ['${b.category} · ${b.city}', b.description, if (b.statusReason != null) 'Reason: ${b.statusReason}'].join('\n'),
                  status: b.isArchived ? 'Archived' : b.status,
                  actions: [
                    OutlinedButton(onPressed: () => context.go('/admin/businesses/${b.id}'), child: const Text('Manage')),
                    ..._moderation(context, ref, b),
                  ],
                ),
              Pager(
                page: page.page,
                hasMore: page.hasMore,
                onPage: (p) => _set(status: filter.status, archived: filter.archived, page: p),
              ),
            ],
          ),
        ),
      ],
    );
  }
}

class AdminBusinessPage extends ConsumerWidget {
  const AdminBusinessPage({super.key, required this.id});

  final String id;

  Future<void> _edit(BuildContext context, WidgetRef ref, Business business) async {
    final List<Category> categories;
    try {
      categories = await ref.read(categoriesProvider.future);
    } catch (error) {
      if (context.mounted) showMessage(context, errorText(error));
      return;
    }
    if (!context.mounted) return;
    await showFormDialog(
      context,
      title: 'Edit business',
      submitLabel: 'Save business',
      success: 'Business saved',
      fields: businessFields(categories, business),
      fills: [businessLocationFill(ref.read(locationServiceProvider))],
      onSubmit: (v) async {
        await ref.read(apiClientProvider).put('/admin/businesses/$id', businessBody(v));
        reloadAdmin(ref);
      },
    );
  }

  Future<void> _reassign(BuildContext context, WidgetRef ref) => showFormDialog(
    context,
    title: 'Change owner. The new owner gets the listing, its enquiries and quotations.',
    submitLabel: 'Change owner',
    success: 'Owner changed',
    fields: const [
      FieldSpec('ownerEmail', 'New owner email', required: true, keyboard: TextInputType.emailAddress),
      FieldSpec('reason', 'Reason', required: true, lines: 2),
    ],
    onSubmit: (v) async {
      await ref.read(apiClientProvider).put('/admin/businesses/$id/owner', {
        'ownerId': await _ownerId(ref, v['ownerEmail']!),
        'reason': v['reason'],
      });
      reloadAdmin(ref);
    },
  );

  Future<void> _editItem(BuildContext context, WidgetRef ref, Item? item) => showFormDialog(
    context,
    title: item == null ? 'Add product or service' : 'Edit ${item.name}',
    submitLabel: 'Save item',
    success: 'Item saved',
    fields: itemFields(item),
    onSubmit: (v) async {
      final api = ref.read(apiClientProvider);
      final path = '/admin/businesses/$id/items';
      await (item == null ? api.post(path, itemBody(v)) : api.put('$path/${item.id}', itemBody(v)));
      reloadAdmin(ref);
    },
  );

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return PageBody(
      title: 'Business',
      actions: [TextButton(onPressed: () => context.go('/admin'), child: const Text('All businesses'))],
      children: [
        AsyncView(
          value: ref.watch(adminBusinessProvider(id)),
          onRetry: () => ref.invalidate(adminBusinessProvider(id)),
          data: (detail) {
            final b = detail.business;
            return Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Record(
                  b.name,
                  [
                    '${b.category} · ${b.city}',
                    b.description,
                    [b.address, b.phone, b.email, b.website, b.openingHours].whereType<String>().join(' · '),
                    b.latitude == null ? 'No map location: not shown in nearby search' : 'Location: ${b.latitude}, ${b.longitude}',
                    'Owner: ${detail.owner.displayName} (${detail.owner.email})',
                    'Enquiries: ${detail.enquiries} · Quotations: ${detail.quotes}',
                    if (b.statusReason != null) 'Reason: ${b.statusReason}',
                  ].where((s) => s.isNotEmpty).join('\n'),
                  status: b.isArchived ? 'Archived' : b.status,
                  actions: [
                    if (!b.isArchived) ...[
                      FilledButton.icon(
                        onPressed: () => _edit(context, ref, b),
                        icon: const Icon(Icons.edit_outlined, size: 18),
                        label: const Text('Edit business'),
                      ),
                      OutlinedButton(onPressed: () => _reassign(context, ref), child: const Text('Change owner')),
                    ],
                    ..._moderation(context, ref, b),
                    if (!b.isArchived)
                      reasonAction(
                        context,
                        ref,
                        'Archive',
                        '/admin/businesses/$id/archive',
                        title: 'Archive ${b.name}? It leaves public search. History is kept.',
                      ),
                  ],
                ),
                const SizedBox(height: 12),
                Row(
                  children: [
                    Expanded(child: Text('Products and services', style: Theme.of(context).textTheme.titleMedium)),
                    if (!b.isArchived)
                      TextButton.icon(
                        onPressed: () => _editItem(context, ref, null),
                        icon: const Icon(Icons.add),
                        label: const Text('Add item'),
                      ),
                  ],
                ),
                if (detail.items.isEmpty) const EmptyState(icon: Icons.inventory_2_outlined, title: 'Nothing listed'),
                for (final item in detail.items)
                  Card(
                    child: ListTile(
                      title: Text(item.name),
                      subtitle: Text(
                        '${item.type} · ${item.price == null ? 'Price on request' : money(item.price!)}${item.isActive ? '' : ' · Paused'}',
                      ),
                      onTap: b.isArchived ? null : () => _editItem(context, ref, item),
                      trailing: IconButton(
                        tooltip: 'Archive ${item.name}',
                        icon: const Icon(Icons.archive_outlined),
                        onPressed: () async {
                          if (!await confirmAction(
                            context,
                            title: 'Archive ${item.name}?',
                            message: 'It will be removed from the listing.',
                            confirm: 'Archive item',
                          )) {
                            return;
                          }
                          if (!context.mounted) return;
                          await attempt(context, () async {
                            await ref.read(apiClientProvider).delete('/admin/businesses/$id/items/${item.id}');
                            reloadAdmin(ref);
                          }, success: 'Item archived');
                        },
                      ),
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
