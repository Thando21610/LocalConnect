import 'package:dio/dio.dart';
import 'package:file_selector/file_selector.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/models.dart';
import '../../core/network/api_client.dart';
import '../../core/network/api_providers.dart';
import '../../core/widgets/common.dart';

/// Fetches the proof with the admin's token. Images are shown; a PDF is saved to the device.
Future<void> showProof(BuildContext context, WidgetRef ref, Payment payment) => attempt(context, () async {
  final Uint8List bytes;
  try {
    final response = await ref
        .read(dioProvider)
        .get<List<int>>('/api/v1/payments/${payment.id}/proof', options: Options(responseType: ResponseType.bytes));
    bytes = Uint8List.fromList(response.data!);
  } on DioException catch (error) {
    throw ApiException.from(error);
  }
  if (!context.mounted) return;
  final name = payment.proofFileName!;
  if (name.toLowerCase().endsWith('.pdf')) {
    if (kIsWeb) {
      await XFile.fromData(bytes, mimeType: 'application/pdf', name: name).saveTo(name);
    } else {
      final target = await getSaveLocation(suggestedName: name);
      if (target != null) {
        await XFile.fromData(bytes, mimeType: 'application/pdf').saveTo(target.path);
      }
    }
    return;
  }
  await showDialog<void>(
    context: context,
    builder: (dialog) => AlertDialog(
      title: Text('Proof for ${payment.reference}'),
      content: InteractiveViewer(child: Image.memory(bytes, semanticLabel: 'Proof of payment')),
      actions: [TextButton(onPressed: () => Navigator.of(dialog).pop(), child: const Text('Close'))],
    ),
  );
});
