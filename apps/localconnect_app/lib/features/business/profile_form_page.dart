import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/network/api_providers.dart';
import '../../core/widgets/common.dart';
import '../../core/widgets/form.dart';
import 'providers.dart';

class ProfileFormPage extends ConsumerWidget {
  const ProfileFormPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final categories = ref.watch(categoriesProvider);
    return PageBody(
      title: 'Business profile',
      maxWidth: 620,
      children: [
        AsyncView(
          value: ref.watch(dashboardProvider),
          onRetry: () => ref.invalidate(dashboardProvider),
          data: (d) => AsyncView(
            value: categories,
            onRetry: () => ref.invalidate(categoriesProvider),
            data: (options) {
              final b = d.business;
              return ApiForm(
                submitLabel: b == null ? 'Submit for verification' : 'Save changes',
                fields: [
                  FieldSpec('name', 'Business name', initial: b?.name ?? '', required: true),
                  FieldSpec('categoryId', 'Category', initial: '${b?.categoryId ?? ''}', required: true, choices: {
                    for (final c in options) '${c.id}': c.name,
                  }),
                  FieldSpec('description', 'Description', initial: b?.description ?? '', required: true, lines: 4),
                  FieldSpec('city', 'Town or city', initial: b?.city ?? '', required: true),
                  FieldSpec('address', 'Street address or area', initial: b?.address ?? ''),
                  FieldSpec('phone', 'Business phone', initial: b?.phone ?? '', keyboard: TextInputType.phone),
                  FieldSpec('email', 'Business email', initial: b?.email ?? '', keyboard: TextInputType.emailAddress),
                  FieldSpec('website', 'Website', initial: b?.website ?? '', keyboard: TextInputType.url, hint: 'https://'),
                  FieldSpec('openingHours', 'Opening hours', initial: b?.openingHours ?? ''),
                ],
                onSubmit: (v) async {
                  final body = {...v, 'categoryId': int.parse(v['categoryId']!)};
                  final api = ref.read(apiClientProvider);
                  await (b == null ? api.post('/business/profile', body) : api.put('/business/profile', body));
                  ref.invalidate(dashboardProvider);
                  if (context.mounted) {
                    showMessage(context, 'Business profile saved');
                    context.go('/biz');
                  }
                },
              );
            },
          ),
        ),
      ],
    );
  }
}
