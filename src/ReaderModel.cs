using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace Rossi
{
    // The system CPU runtime is loaded only for OCR. The two inputs are fixed
    // assembly resources. Do not load a DLL or a model from the user's CWD.
    // Slot numbers follow the append-only OrtApi v12 C ABI (onnxruntime_c_api.h).
    internal sealed class ReaderModel : IDisposable
    {
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("onnxruntime.dll",ExactSpelling=true)] static extern IntPtr OrtGetApiBase();
        delegate IntPtr ApiVersion(uint version);
        delegate IntPtr MakeEnv(int level,string id,out IntPtr env);
        delegate IntPtr MakeOptions(out IntPtr output);
        delegate IntPtr Configure(IntPtr target,int value);
        delegate IntPtr ConfigEntry(IntPtr options,string key,string value);
        delegate IntPtr Function(IntPtr handle);
        delegate void Release(IntPtr handle);
        delegate IntPtr MakeSession(IntPtr env,IntPtr model,IntPtr size,IntPtr options,out IntPtr result);
        delegate IntPtr MakeMemory(int allocator,int type,out IntPtr memory);
        delegate IntPtr MakeTensor(IntPtr memory,IntPtr data,IntPtr length,long[] shape,IntPtr rank,int type,out IntPtr tensor);
        delegate IntPtr RunModel(IntPtr session,IntPtr options,ref IntPtr names,ref IntPtr inputs,IntPtr n,
                                 ref IntPtr outputs,IntPtr m,out IntPtr result);
        delegate IntPtr Query(IntPtr handle,out IntPtr output);
        delegate IntPtr Metadata(IntPtr meta,IntPtr allocator,string key,out IntPtr value);
        delegate IntPtr Free(IntPtr allocator,IntPtr value);

        readonly IntPtr api;
        IntPtr env,session,memory,inputName,outputName;
        readonly RunModel run;
        readonly MakeTensor tensor;
        readonly Query data,shape,count;
        readonly Release freeTensor,freeShape;

        static T Bind<T>(IntPtr table,int slot) where T:class
        {
            var ptr=Marshal.ReadIntPtr(table,slot*IntPtr.Size);
            if(ptr==IntPtr.Zero)throw new NotSupportedException("Missing inference API.");
            return (T)(object)Marshal.GetDelegateForFunctionPointer(ptr,typeof(T));
        }
        void Check(IntPtr status)
        {
            if(status==IntPtr.Zero)return;
            string message;
            try{message=Marshal.PtrToStringAnsi(Bind<Function>(api,2)(status));}
            finally{Bind<Release>(api,93)(status);}
            throw new InvalidOperationException(message);
        }
        internal unsafe ReaderModel(bool recognition,int threads)
        {
            var root=OrtGetApiBase();
            if(root==IntPtr.Zero)throw new NotSupportedException();
            api=Bind<ApiVersion>(root,0)(12);
            if(api==IntPtr.Zero)throw new NotSupportedException("Windows inference runtime is too old.");
            run=Bind<RunModel>(api,9);tensor=Bind<MakeTensor>(api,49);
            data=Bind<Query>(api,51);shape=Bind<Query>(api,65);count=Bind<Query>(api,64);
            freeTensor=Bind<Release>(api,96);freeShape=Bind<Release>(api,99);
            IntPtr options=IntPtr.Zero;
            try{
                Check(Bind<MakeEnv>(api,3)(3,"Rossi",out env));
                Check(Bind<Function>(api,6)(env)); // DisableTelemetryEvents
                Check(Bind<MakeOptions>(api,10)(out options));
                Check(Bind<Configure>(api,24)(options,threads));
                Check(Bind<ConfigEntry>(api,130)(options,"session.intra_op.allow_spinning","0"));
                Check(Bind<Function>(api,19)(options)); // don't retain peak activation memory
                using(var source=Assembly.GetExecutingAssembly().GetManifestResourceStream(
                    recognition?"rossi.rec.onnx":"rossi.det.onnx") as UnmanagedMemoryStream){
                    if(source==null)throw new FileNotFoundException("Missing local OCR resource.");
                    Check(Bind<MakeSession>(api,8)(env,(IntPtr)source.PositionPointer,
                        (IntPtr)source.Length,options,out session));
                }
                Check(Bind<MakeMemory>(api,69)(1,0,out memory));
                inputName=Marshal.StringToHGlobalAnsi("x");
                outputName=Marshal.StringToHGlobalAnsi("fetch_name_0");
            }
            catch{Dispose();throw;}
            finally{if(options!=IntPtr.Zero)Bind<Release>(api,100)(options);}
        }
        internal unsafe string[] Alphabet()
        {
            IntPtr meta=IntPtr.Zero,allocator=IntPtr.Zero,value=IntPtr.Zero;
            try{
                Check(Bind<Query>(api,111)(session,out meta));
                Check(Bind<MakeOptions>(api,78)(out allocator));
                Check(Bind<Metadata>(api,116)(meta,allocator,"character",out value));
                if(value==IntPtr.Zero)throw new InvalidDataException("Missing OCR alphabet.");
                byte* p=(byte*)value;
                int n=0;
                while(n<200000 && p[n]!=0)n++;
                if(n==200000)throw new InvalidDataException();
                var list=("\n"+Encoding.UTF8.GetString(p,n)+"\n ").Split('\n');
                if(list.Length!=18710)throw new InvalidDataException("Unexpected OCR alphabet.");
                return list;
            }
            finally{
                if(value!=IntPtr.Zero)Check(Bind<Free>(api,76)(allocator,value));
                if(meta!=IntPtr.Zero)Bind<Release>(api,118)(meta);
            }
        }
        // Consume scores while OrtValue owns them. A line contains a distribution
        // over 18,710 symbols at each step. Never copy that onto the managed heap.
        internal unsafe delegate void Consume(float* scores,int length);
        internal unsafe void Evaluate(float[] pixels,int batch,int width,int height,Consume consume)
        {
            if(width<1 || height<1 || batch<1 || pixels.Length<checked(width*height*3*batch))
                throw new ArgumentException("Invalid tensor.");
            IntPtr one=(IntPtr)1,source=IntPtr.Zero,result=IntPtr.Zero,info=IntPtr.Zero;
            fixed(float* input=pixels){
                try{
                    Check(tensor(memory,(IntPtr)input,(IntPtr)(pixels.Length*4),
                        new long[]{batch,3,height,width},(IntPtr)4,1,out source));
                    Check(run(session,IntPtr.Zero,ref inputName,ref source,one,ref outputName,one,out result));
                    IntPtr n,p;
                    Check(shape(result,out info));Check(count(info,out n));Check(data(result,out p));
                    if(n.ToInt64()<=0 || n.ToInt64()>Int32.MaxValue || p==IntPtr.Zero)throw new InvalidDataException();
                    consume((float*)p,n.ToInt32());
                }
                finally{
                    if(info!=IntPtr.Zero)freeShape(info);
                    if(result!=IntPtr.Zero)freeTensor(result);
                    if(source!=IntPtr.Zero)freeTensor(source);
                }
            }
        }
        void Drop(ref IntPtr p,int slot)
        {
            if(p==IntPtr.Zero)return;
            Bind<Release>(api,slot)(p);p=IntPtr.Zero;
        }
        public void Dispose()
        {
            if(inputName!=IntPtr.Zero){Marshal.FreeHGlobal(inputName);inputName=IntPtr.Zero;}
            if(outputName!=IntPtr.Zero){Marshal.FreeHGlobal(outputName);outputName=IntPtr.Zero;}
            Drop(ref session,95);Drop(ref memory,94);Drop(ref env,92);
        }
    }
}
